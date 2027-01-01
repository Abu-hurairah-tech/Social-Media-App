using System.Text.Json;
using System.Text.Json.Serialization;
using CampusConnect.Api.Data;
using CampusConnect.Api.Security;
using CampusConnect.Api.Services;
using Microsoft.Extensions.FileProviders;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = 8 * 1024 * 1024; // 8 MB cap (supports 5 MB multipart uploads)
});

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
    });

var allowedOriginsEnv = Environment.GetEnvironmentVariable("CAMPUS_ALLOWED_ORIGINS");
var allowedOrigins = string.IsNullOrWhiteSpace(allowedOriginsEnv)
    ? Array.Empty<string>()
    : allowedOriginsEnv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

builder.Services.AddCors(options =>
{
    options.AddPolicy("CampusCors", policy =>
    {
        if (allowedOrigins.Length > 0)
        {
            policy
                .WithOrigins(allowedOrigins)
                .AllowAnyHeader()
                .AllowAnyMethod()
                .AllowCredentials();
        }
        else
        {
            policy
                .AllowAnyOrigin()
                .AllowAnyHeader()
                .AllowAnyMethod();
        }
    });
});

builder.Services.AddSingleton<PasswordHasher>();
builder.Services.AddSingleton<JwtTokenService>();
builder.Services.AddSingleton<JsonDataStore>();
builder.Services.AddSingleton<RealtimeEventBus>();
builder.Services.AddSingleton<EmailService>();

var configuredUrls = Environment.GetEnvironmentVariable("ASPNETCORE_URLS");
var portEnv = Environment.GetEnvironmentVariable("PORT");
if (string.IsNullOrWhiteSpace(configuredUrls) && !args.Any(a => a.StartsWith("--urls", StringComparison.OrdinalIgnoreCase)))
{
    if (!string.IsNullOrWhiteSpace(portEnv) && int.TryParse(portEnv, out var port) && port > 0 && port <= 65535)
    {
        builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
    }
    else
    {
        builder.WebHost.UseUrls("http://localhost:5000");
    }
}

var app = builder.Build();

// Eagerly hydrate JSON database & seed data on startup
using (var scope = app.Services.CreateScope())
{
    var store = scope.ServiceProvider.GetRequiredService<JsonDataStore>();
    await store.InitializeAsync();
}

app.UseMiddleware<GlobalExceptionMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseCors("CampusCors");
app.UseMiddleware<StaticAssetBoundaryMiddleware>();

// Locate repository root containing index.html and pages/ so Kestrel serves the frontend seamlessly
var frontendRoot = LocateFrontendRoot(app.Environment.ContentRootPath);
if (frontendRoot is not null)
{
    var fileProvider = new PhysicalFileProvider(frontendRoot);
    app.UseDefaultFiles(new DefaultFilesOptions
    {
        FileProvider = fileProvider,
        DefaultFileNames = new List<string> { "index.html" }
    });
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = fileProvider,
        OnPrepareResponse = ctx =>
        {
            ctx.Context.Response.Headers["Cache-Control"] = "no-cache, must-revalidate";
        }
    });
    app.Logger.LogInformation("Serving CampusConnect frontend static files from {FrontendRoot}", frontendRoot);
}

// Mount persistent /uploads directory for real user-uploaded images & PDFs
var uploadsDir = Path.Combine(JsonDataStore.ResolveDataDirectory(app.Configuration, app.Environment), "uploads");
Directory.CreateDirectory(uploadsDir);
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(uploadsDir),
    RequestPath = "/uploads",
    OnPrepareResponse = ctx =>
    {
        ctx.Context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        ctx.Context.Response.Headers["Cache-Control"] = "public, max-age=86400";
    }
});

app.UseMiddleware<RateLimitingMiddleware>();
app.UseMiddleware<JwtAuthMiddleware>();
app.MapControllers();

app.Run();

static string? LocateFrontendRoot(string contentRoot)
{
    var candidates = new[] { contentRoot, AppContext.BaseDirectory, Directory.GetCurrentDirectory() };
    foreach (var start in candidates)
    {
        var dir = new DirectoryInfo(start);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "index.html")) &&
                Directory.Exists(Path.Combine(dir.FullName, "pages")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }
    }
    return null;
}
