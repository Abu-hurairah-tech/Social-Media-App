using System.Security.Claims;
using CampusConnect.Api.Data;

namespace CampusConnect.Api.Security;

public sealed class JwtAuthMiddleware
{
    private readonly RequestDelegate _next;

    public JwtAuthMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, JwtTokenService jwtService, JsonDataStore store)
    {
        var authHeader = context.Request.Headers.Authorization.FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(authHeader) &&
            authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            var token = authHeader["Bearer ".Length..].Trim();
            var principal = jwtService.ValidateToken(token);
            if (principal is not null)
            {
                var sid = principal.FindFirstValue("sid");
                if (string.IsNullOrWhiteSpace(sid) || store.IsSessionActive(sid))
                {
                    context.User = principal;
                }
            }
        }

        await _next(context);
    }
}

public static class HttpContextUserExtensions
{
    public static bool IsDemoSessionAllowed(this HttpContext context)
    {
        var envOverride = Environment.GetEnvironmentVariable("CAMPUS_ALLOW_DEMO_SESSION");
        if (!string.IsNullOrWhiteSpace(envOverride))
            return string.Equals(envOverride.Trim(), "true", StringComparison.OrdinalIgnoreCase);

        var env = context.RequestServices.GetService<IWebHostEnvironment>();
        if (env is not null && env.IsProduction())
            return false;

        var config = context.RequestServices.GetService<IConfiguration>();
        return config?.GetValue("Auth:AllowDemoSession", true) ?? true;
    }

    public static string? GetAuthenticatedUserId(this HttpContext context)
    {
        if (context.User.Identity?.IsAuthenticated != true)
            return null;

        return context.User.FindFirstValue(ClaimTypes.NameIdentifier)
               ?? context.User.FindFirstValue("sub");
    }

    public static string? GetCurrentSessionId(this HttpContext context)
    {
        if (context.User.Identity?.IsAuthenticated != true)
            return null;

        return context.User.FindFirstValue("sid");
    }

    public static string ResolveActorUserId(this HttpContext context, string? requestedUserId = null, string defaultId = "u1")
    {
        var authId = context.GetAuthenticatedUserId();
        if (!string.IsNullOrWhiteSpace(authId))
            return authId;

        if (context.IsDemoSessionAllowed())
        {
            var headerId = context.Request.Headers["X-Campus-User-Id"].FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(headerId))
                return headerId.Trim();

            if (!string.IsNullOrWhiteSpace(requestedUserId))
                return requestedUserId.Trim();
        }

        return defaultId;
    }

    public static string GetCurrentUserId(this HttpContext context, string defaultId = "u1")
        => context.ResolveActorUserId(null, defaultId);

    public static async Task<CampusConnect.Api.Models.UserEntity?> ResolveActorUserAsync(this HttpContext context, JsonDataStore store)
    {
        var actorId = context.ResolveActorUserId();
        return await store.ReadAsync(db => db.Users.FirstOrDefault(u => u.Id == actorId));
    }

    public static bool IsSpoofingAttempt(this HttpContext context, string? requestedUserId)
    {
        if (string.IsNullOrWhiteSpace(requestedUserId))
            return false;

        var authId = context.GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(authId))
            return false;

        return !string.Equals(authId, requestedUserId.Trim(), StringComparison.Ordinal);
    }

    public static bool IsOwnerOrDemo(this HttpContext context, string resourceOwnerId)
    {
        var actorId = context.ResolveActorUserId();
        return string.Equals(actorId, resourceOwnerId, StringComparison.Ordinal);
    }

    public static bool IsSystemResetAllowed(this HttpContext context, IHostEnvironment env)
    {
        var envOverride = Environment.GetEnvironmentVariable("CAMPUS_ALLOW_SYSTEM_RESET");
        if (!string.IsNullOrWhiteSpace(envOverride))
            return string.Equals(envOverride.Trim(), "true", StringComparison.OrdinalIgnoreCase);

        return env.IsDevelopment();
    }

    public static string ResolveClientIp(this HttpContext context)
    {
        var trustProxy = string.Equals(Environment.GetEnvironmentVariable("CAMPUS_TRUST_PROXY"), "true", StringComparison.OrdinalIgnoreCase)
                         || !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RENDER"))
                         || !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RAILWAY_ENVIRONMENT"));

        if (trustProxy)
        {
            var forwarded = context.Request.Headers["X-Forwarded-For"].FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(forwarded))
            {
                foreach (var part in forwarded.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (System.Net.IPAddress.TryParse(part, out var parsed))
                        return parsed.ToString();
                }
            }
        }

        return context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    }
}
