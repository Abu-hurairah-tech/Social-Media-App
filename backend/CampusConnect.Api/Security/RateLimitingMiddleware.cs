using System.Collections.Concurrent;
using System.Text.Json;

namespace CampusConnect.Api.Security;

/// <summary>
/// Thread-safe per-IP sliding-window rate limiter protecting auth and general API endpoints.
/// </summary>
public sealed class RateLimitingMiddleware
{
    private const int WindowSeconds = 60;
    private const int AuthLimitPerWindow = 80;
    private const int ApiLimitPerWindow = 800;

    private static readonly ConcurrentDictionary<string, Bucket> Buckets = new(StringComparer.Ordinal);
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly RequestDelegate _next;

    public RateLimitingMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public static void ResetAllBuckets() => Buckets.Clear();

    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.Request.Path.StartsWithSegments("/api") ||
            context.Request.Path.StartsWithSegments("/api/health") ||
            context.Request.Path.StartsWithSegments("/api/docs") ||
            context.Request.Path.StartsWithSegments("/api/system/reset"))
        {
            await _next(context);
            return;
        }

        var isAuth = context.Request.Path.StartsWithSegments("/api/auth");
        var scope = isAuth ? "auth" : "api";
        var limit = isAuth ? AuthLimitPerWindow : ApiLimitPerWindow;
        var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var key = $"{scope}:{ip}";

        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var cutoff = now - (WindowSeconds * 1000L);
        var bucket = Buckets.GetOrAdd(key, _ => new Bucket());

        int currentCount;
        bool allowed;
        lock (bucket)
        {
            while (bucket.Timestamps.Count > 0 && bucket.Timestamps.Peek() <= cutoff)
                bucket.Timestamps.Dequeue();

            if (bucket.Timestamps.Count >= limit)
            {
                allowed = false;
                currentCount = bucket.Timestamps.Count;
            }
            else
            {
                bucket.Timestamps.Enqueue(now);
                allowed = true;
                currentCount = bucket.Timestamps.Count;
            }
        }

        context.Response.Headers["X-RateLimit-Limit"] = limit.ToString();
        context.Response.Headers["X-RateLimit-Remaining"] = Math.Max(0, limit - currentCount).ToString();

        if (!allowed)
        {
            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            context.Response.ContentType = "application/json; charset=utf-8";
            context.Response.Headers["Retry-After"] = WindowSeconds.ToString();

            var payload = new
            {
                success = false,
                message = "Too many requests. Please wait a moment and try again.",
                retryAfterSeconds = WindowSeconds
            };
            await context.Response.WriteAsync(JsonSerializer.Serialize(payload, JsonOptions));
            return;
        }

        await _next(context);
    }

    private sealed class Bucket
    {
        public Queue<long> Timestamps { get; } = new();
    }
}
