using System.Text.Json;
using System.Text.Json.Serialization;
using CampusConnect.Api.Data;
using CampusConnect.Api.Security;
using Microsoft.Extensions.FileProviders;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = 2 * 1024 * 1024; // 2 MB cap
});

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
    });

builder.Services.AddCors(options =>
{
    options.AddPolicy("CampusCors", policy =>
    {
        policy
            .AllowAnyOrigin()
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

builder.Services.AddSingleton<PasswordHasher>();
builder.Services.AddSingleton<JwtTokenService>();
builder.Services.AddSingleton<JsonDataStore>();

var configuredUrls = Environment.GetEnvironmentVariable("ASPNETCORE_URLS");
if (string.IsNullOrWhiteSpace(configuredUrls) && !args.Any(a => a.StartsWith("--urls", StringComparison.OrdinalIgnoreCase)))
{
    builder.WebHost.UseUrls("http://localhost:5000");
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
        FileProvider = fileProvider
    });
    app.Logger.LogInformation("Serving CampusConnect frontend static files from {FrontendRoot}", frontendRoot);
}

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
