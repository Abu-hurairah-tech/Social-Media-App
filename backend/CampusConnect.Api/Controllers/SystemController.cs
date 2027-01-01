using System.Net;
using System.Text;
using CampusConnect.Api.Data;
using CampusConnect.Api.Security;
using Microsoft.AspNetCore.Mvc;

namespace CampusConnect.Api.Controllers;

[ApiController]
[Route("api")]
public sealed class SystemController : ControllerBase
{
    private static readonly DateTime StartedAtUtc = DateTime.UtcNow;
    private readonly JsonDataStore _store;
    private readonly IHostEnvironment _env;

    public SystemController(JsonDataStore store, IHostEnvironment env)
    {
        _store = store;
        _env = env;
    }

    [HttpGet("health")]
    public async Task<IActionResult> Health()
    {
        var counts = await _store.ReadAsync(db => new
        {
            users = db.Users.Count,
            posts = db.Posts.Count,
            comments = db.Comments.Count,
            friendRequests = db.FriendRequests.Count,
            conversations = db.Conversations.Count,
            messages = db.Messages.Count,
            groups = db.Groups.Count,
            marketplace = db.Marketplace.Count,
            adCampaigns = db.AdCampaigns.Count,
            orders = db.Orders.Count,
            notifications = db.Notifications.Count,
            opportunities = db.Opportunities.Count,
            activeSessions = db.Sessions.Count(s => !s.IsRevoked)
        });

        return Ok(new
        {
            status = "healthy",
            service = "CampusConnect.Api",
            framework = $".NET {Environment.Version}",
            uptimeSeconds = Math.Round((DateTime.UtcNow - StartedAtUtc).TotalSeconds, 1),
            timestamp = DateTime.UtcNow.ToString("O"),
            persistence = new
            {
                externalVolume = _store.IsExternalVolumeConfigured
            },
            database = new
            {
                engine = "SQLite (EF Core 10)",
                walMode = true,
                sizeBytes = _store.GetDatabaseSizeBytes(),
                migrations = _store.AppliedMigrations
            },
            counts
        });
    }

    [HttpGet("bootstrap")]
    public async Task<IActionResult> Bootstrap()
    {
        var viewerId = HttpContext.ResolveActorUserId();
        var snapshot = await _store.GetBootstrapAsync(viewerId);
        return Ok(snapshot);
    }

    [HttpPost("system/reset")]
    public async Task<IActionResult> Reset()
    {
        if (!HttpContext.IsSystemResetAllowed(_env))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "System reset is disabled in this environment." });
        }

        RateLimitingMiddleware.ResetAllBuckets();
        var viewerId = HttpContext.ResolveActorUserId();
        var snapshot = await _store.ResetToSeedAsync(viewerId);
        return Ok(snapshot);
    }

    [HttpGet("docs")]
    public IActionResult Docs()
    {
        var endpoints = BuildEndpointCatalog();
        var payload = new
        {
            name = "CampusConnect ASP.NET Core REST API",
            version = "v5.0.0",
            framework = $".NET {Environment.Version}",
            database = "SQLite (EF Core 10, WAL Mode, Normalized Foreign Keys)",
            auth = "HS256 Bearer JWT + RBAC + Rotating Refresh Tokens + RFC 6238 TOTP 2FA + Email Reset",
            security = new[]
            {
                "RFC 6238 TOTP Two-Factor Authentication with local ISO/IEC 18004 QR SVG & 6 recovery codes",
                "Role-Based Access Control (Student, Faculty, Admin) with moderation queue",
                "Multipart file uploads verified by extension + magic bytes (PNG/JPG/WebP/GIF/PDF, 5 MB max)",
                "Email verification codes & 15-minute SHA-256 password reset tokens",
                "Refresh token rotation & immediate server-side JWT session revocation",
                "5-attempt brute-force account lockout (423 Locked) & per-IP sliding-window rate limiting (429)",
                "Security audit logging, Content-Security-Policy, Permissions-Policy & static allowlist"
            },
            endpoints
        };

        var forceJson = string.Equals(Request.Query["format"], "json", StringComparison.OrdinalIgnoreCase);
        var wantsHtml = !forceJson && Request.Headers.Accept.Any(a =>
            a is not null && a.Contains("text/html", StringComparison.OrdinalIgnoreCase));

        if (wantsHtml)
        {
            return Content(RenderDocsHtml(endpoints), "text/html; charset=utf-8");
        }

        return Ok(payload);
    }

    private sealed record EndpointDoc(string Method, string Route, string Domain, string Description);

    private static EndpointDoc[] BuildEndpointCatalog() => new[]
    {
        new EndpointDoc("GET", "/api/health", "System", "Service health, .NET runtime version, uptime, and entity counts"),
        new EndpointDoc("GET", "/api/bootstrap", "System", "Full sanitized database snapshot across all 10 domain collections"),
        new EndpointDoc("POST", "/api/system/reset", "System", "Reset JSON database back to default academic seed data"),
        new EndpointDoc("GET", "/api/docs", "System", "Interactive HTML API explorer (pass Accept: application/json or ?format=json for JSON)"),

        new EndpointDoc("POST", "/api/auth/login", "Auth", "Authenticate by email or studentId + password, returns HS256 JWT"),
        new EndpointDoc("POST", "/api/auth/register", "Auth", "Register a new student account and issue HS256 JWT"),
        new EndpointDoc("POST", "/api/auth/demo-token", "Auth", "Issue a JWT for an existing seeded/demo userId"),
        new EndpointDoc("GET", "/api/auth/me", "Auth", "Return authenticated user profile (requires Bearer JWT)"),
        new EndpointDoc("POST", "/api/auth/refresh", "Auth", "Rotate refresh token and issue new JWT"),
        new EndpointDoc("POST", "/api/auth/logout", "Auth", "Revoke current session immediately"),
        new EndpointDoc("POST", "/api/auth/logout-all", "Auth", "Revoke all active sessions for caller"),
        new EndpointDoc("GET", "/api/auth/sessions", "Auth", "List active server-side sessions for caller"),
        new EndpointDoc("DELETE", "/api/auth/sessions/{sessionId}", "Auth", "Revoke a specific active session"),
        new EndpointDoc("GET", "/api/auth/audit-log", "Auth", "Fetch recent security audit events for caller"),
        new EndpointDoc("POST", "/api/auth/2fa/setup", "Auth", "Generate pending RFC 6238 TOTP secret & otpauth URI"),
        new EndpointDoc("POST", "/api/auth/2fa/enable", "Auth", "Verify TOTP code, enable 2FA, and return 6 recovery codes"),
        new EndpointDoc("POST", "/api/auth/2fa/disable", "Auth", "Disable 2FA with password or valid TOTP/recovery code"),
        new EndpointDoc("POST", "/api/auth/change-password", "Auth", "Change password for authenticated user (requires Bearer JWT)"),

        new EndpointDoc("GET", "/api/notifications", "Notifications", "List notifications & unread count for caller"),
        new EndpointDoc("POST", "/api/notifications/{id}/read", "Notifications", "Mark single notification as read"),
        new EndpointDoc("POST", "/api/notifications/read-all", "Notifications", "Mark all caller notifications as read"),

        new EndpointDoc("GET", "/api/opportunities?type=&q=", "Opportunities", "List Research/Internship/TA/Fellowship opportunities"),
        new EndpointDoc("POST", "/api/opportunities", "Opportunities", "Publish a new campus opportunity"),
        new EndpointDoc("POST", "/api/opportunities/{id}/apply", "Opportunities", "Easy Apply to opportunity & notify poster"),
        new EndpointDoc("DELETE", "/api/opportunities/{id}", "Opportunities", "Delete opportunity (poster only)"),

        new EndpointDoc("GET", "/api/search?q=", "Search", "Unified cross-entity search across users, posts, groups, marketplace, and opportunities"),

        new EndpointDoc("GET", "/api/users?q=&major=", "Users", "Search registered student directory"),
        new EndpointDoc("GET", "/api/users/{id}", "Users", "Fetch single user profile"),
        new EndpointDoc("PUT", "/api/users/{id}", "Users", "Update own academic profile fields (syncs marketplace sellerName)"),
        new EndpointDoc("POST", "/api/users/{id}/skills/endorse", "Users", "Toggle peer skill endorsement & notify owner"),

        new EndpointDoc("GET", "/api/posts?userId=&category=&groupId=", "Posts", "List coursework posts (newest first)"),
        new EndpointDoc("GET", "/api/posts/saved", "Posts", "List bookmarked/saved posts for caller"),
        new EndpointDoc("POST", "/api/posts/{id}/bookmark", "Posts", "Toggle bookmark on a coursework post"),
        new EndpointDoc("GET", "/api/posts/{id}", "Posts", "Fetch single post"),
        new EndpointDoc("POST", "/api/posts", "Posts", "Create coursework post"),
        new EndpointDoc("PUT", "/api/posts/{id}", "Posts", "Edit own coursework post"),
        new EndpointDoc("DELETE", "/api/posts/{id}", "Posts", "Delete own post, comments, and decrement group postCount"),
        new EndpointDoc("POST", "/api/posts/{id}/reactions", "Posts", "Toggle exclusive user reaction (like/heart/celebrate/idea/thinking)"),
        new EndpointDoc("GET", "/api/posts/{id}/comments", "Posts", "List comments for post (chronological)"),
        new EndpointDoc("POST", "/api/posts/{id}/comments", "Posts", "Add root or nested reply comment"),
        new EndpointDoc("POST", "/api/posts/{postId}/comments/{commentId}/reactions", "Posts", "Toggle like reaction on a comment"),
        new EndpointDoc("DELETE", "/api/posts/{postId}/comments/{commentId}", "Posts", "Delete comment and nested replies (comment or post owner)"),
        new EndpointDoc("POST", "/api/posts/{id}/share", "Posts", "Increment shares and optionally create quoted feed/group post"),

        new EndpointDoc("GET", "/api/friends?userId=", "Friends", "List connected peers"),
        new EndpointDoc("GET", "/api/friends/requests?userId=", "Friends", "List pending incoming & outgoing requests"),
        new EndpointDoc("POST", "/api/friends/requests", "Friends", "Send friend request"),
        new EndpointDoc("POST", "/api/friends/requests/{requestId}/respond", "Friends", "Accept or decline a friend request (recipient only)"),
        new EndpointDoc("DELETE", "/api/friends/requests/{requestId}", "Friends", "Cancel or remove a pending friend request"),
        new EndpointDoc("DELETE", "/api/friends/{targetUserId}", "Friends", "Remove mutual friend connection"),

        new EndpointDoc("GET", "/api/chat/conversations?userId=", "Chat", "List conversations for current user with per-user unread counts"),
        new EndpointDoc("POST", "/api/chat/conversations", "Chat", "Get existing or start new direct conversation"),
        new EndpointDoc("GET", "/api/chat/conversations/{roomId}/messages", "Chat", "List messages in conversation (participants only)"),
        new EndpointDoc("POST", "/api/chat/conversations/{roomId}/messages", "Chat", "Append message and increment recipient unread count"),
        new EndpointDoc("POST", "/api/chat/conversations/{roomId}/read", "Chat", "Mark conversation as read for caller"),

        new EndpointDoc("GET", "/api/groups", "Groups", "List study groups"),
        new EndpointDoc("GET", "/api/groups/{id}", "Groups", "Get study group details"),
        new EndpointDoc("GET", "/api/groups/{id}/posts", "Groups", "List posts in a study group"),
        new EndpointDoc("POST", "/api/groups", "Groups", "Create study group"),
        new EndpointDoc("PUT", "/api/groups/{id}", "Groups", "Update study group (creator only)"),
        new EndpointDoc("DELETE", "/api/groups/{id}", "Groups", "Delete study group (creator only)"),
        new EndpointDoc("POST", "/api/groups/{id}/membership", "Groups", "Toggle join/leave group membership"),

        new EndpointDoc("GET", "/api/marketplace?category=", "Marketplace", "List marketplace items"),
        new EndpointDoc("GET", "/api/marketplace/{id}", "Marketplace", "Get marketplace item details"),
        new EndpointDoc("POST", "/api/marketplace", "Marketplace", "Create marketplace listing"),
        new EndpointDoc("PUT", "/api/marketplace/{id}", "Marketplace", "Update marketplace listing (seller only)"),
        new EndpointDoc("DELETE", "/api/marketplace/{id}", "Marketplace", "Delete marketplace listing (seller only)"),
        new EndpointDoc("PATCH", "/api/marketplace/{id}/status", "Marketplace", "Update listing status available/sold (seller only)"),

        new EndpointDoc("GET", "/api/ads?activeOnly=&placement=", "Ads", "List ad campaigns"),
        new EndpointDoc("GET", "/api/ads/{id}", "Ads", "Get single ad campaign"),
        new EndpointDoc("POST", "/api/ads", "Ads", "Create ad campaign (sanitizes ctaLink)"),
        new EndpointDoc("PATCH", "/api/ads/{id}/status", "Ads", "Toggle campaign status active/paused"),
        new EndpointDoc("DELETE", "/api/ads/{id}", "Ads", "Delete ad campaign"),
        new EndpointDoc("POST", "/api/ads/{id}/impression", "Ads", "Record impression for active ad"),
        new EndpointDoc("POST", "/api/ads/{id}/click", "Ads", "Record click and spend increment for active ad"),

        new EndpointDoc("GET", "/api/orders?userId=", "Orders", "List order history for caller"),
        new EndpointDoc("GET", "/api/orders/{id}", "Orders", "Fetch single order receipt by order ID or TXN reference"),
        new EndpointDoc("POST", "/api/orders", "Orders", "Complete checkout (prevents double-spend with 409 Conflict)"),

        new EndpointDoc("GET", "/api/posts?page=&limit=", "Posts", "Paginated EF Core SQLite post feed query"),
        new EndpointDoc("PUT", "/api/posts/{postId}/comments/{commentId}", "Posts", "Edit own comment & broadcast SSE comment:updated"),
        new EndpointDoc("POST", "/api/chat/conversations/{roomId}/typing", "Chat", "Broadcast live SSE typing indicator to peer"),
        new EndpointDoc("GET", "/api/events/status", "Realtime", "SSE connection telemetry and active client count"),
        new EndpointDoc("GET", "/api/events/stream?userId=", "Realtime", "Server-Sent Events live stream with 20s heartbeat"),
        new EndpointDoc("POST", "/api/uploads", "Uploads", "Multipart image/PDF upload with magic-byte validation (5 MB max)"),
        new EndpointDoc("GET", "/api/uploads", "Uploads", "List uploaded files metadata"),
        new EndpointDoc("POST", "/api/reports", "Moderation", "Submit post/comment report to moderation queue"),
        new EndpointDoc("GET", "/api/admin/analytics", "Admin (RBAC)", "Platform KPIs, SSE streams & SQLite telemetry (Admin/Faculty)"),
        new EndpointDoc("GET", "/api/admin/reports", "Admin (RBAC)", "List moderation reports (Admin/Faculty)"),
        new EndpointDoc("POST", "/api/admin/reports/{id}/resolve", "Admin (RBAC)", "Dismiss or remove reported content (Admin/Faculty)"),
        new EndpointDoc("PATCH", "/api/admin/users/{id}/role", "Admin (RBAC)", "Update user role & scholar verification (Admin only)"),
        new EndpointDoc("POST", "/api/auth/verify-email/send", "Auth", "Generate/send 6-digit university email verification code"),
        new EndpointDoc("POST", "/api/auth/verify-email/confirm", "Auth", "Verify university email code"),
        new EndpointDoc("POST", "/api/auth/forgot-password", "Auth", "Issue 15-minute SHA-256 password reset token"),
        new EndpointDoc("POST", "/api/auth/reset-password", "Auth", "Reset password using token & revoke old sessions")
    };

    private static string RenderDocsHtml(EndpointDoc[] endpoints)
    {
        var rows = new StringBuilder();
        foreach (var ep in endpoints)
        {
            var badgeClass = ep.Method switch
            {
                "GET" => "m-get",
                "POST" => "m-post",
                "PUT" => "m-put",
                "PATCH" => "m-patch",
                "DELETE" => "m-del",
                _ => "m-get"
            };
            rows.Append($"<tr><td><span class=\"badge {badgeClass}\">{WebUtility.HtmlEncode(ep.Method)}</span></td>" +
                        $"<td><code>{WebUtility.HtmlEncode(ep.Route)}</code></td>" +
                        $"<td>{WebUtility.HtmlEncode(ep.Domain)}</td>" +
                        $"<td>{WebUtility.HtmlEncode(ep.Description)}</td></tr>");
        }

        return $$"""
<!DOCTYPE html>
<html lang="en">
<head>
  <meta charset="UTF-8" />
  <meta name="viewport" content="width=device-width, initial-scale=1.0" />
  <title>CampusConnect API Explorer — v5.0.0</title>
  <style>
    :root { color-scheme: light dark; font-family: system-ui, -apple-system, Segoe UI, Roboto, sans-serif; }
    body { margin: 0; padding: 24px; background: #0f172a; color: #e2e8f0; }
    .wrap { max-width: 1120px; margin: 0 auto; }
    .header { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 16px; margin-bottom: 20px; }
    h1 { margin: 0; font-size: 1.5rem; }
    .sub { color: #94a3b8; font-size: 0.9rem; margin-top: 4px; }
    .actions { display: flex; gap: 10px; flex-wrap: wrap; }
    a.btn { display: inline-block; padding: 8px 14px; border-radius: 8px; text-decoration: none; font-size: 0.85rem; font-weight: 600; background: #2563eb; color: #fff; }
    a.btn.alt { background: #1e293b; border: 1px solid #334155; }
    .status { padding: 12px 16px; border-radius: 10px; background: #1e293b; border: 1px solid #334155; margin-bottom: 20px; font-size: 0.9rem; }
    .table-wrap { overflow-x: auto; border-radius: 10px; border: 1px solid #334155; background: #1e293b; }
    table { width: 100%; border-collapse: collapse; font-size: 0.88rem; }
    th, td { text-align: left; padding: 10px 14px; border-bottom: 1px solid #334155; }
    th { background: #0b1120; color: #94a3b8; text-transform: uppercase; font-size: 0.72rem; letter-spacing: 0.05em; }
    code { color: #93c5fd; font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace; font-size: 0.84rem; }
    .badge { display: inline-block; padding: 2px 8px; border-radius: 999px; font-size: 0.7rem; font-weight: 700; min-width: 56px; text-align: center; }
    .m-get { background: #065f46; color: #a7f3d0; }
    .m-post { background: #1e40af; color: #bfdbfe; }
    .m-put { background: #92400e; color: #fde68a; }
    .m-patch { background: #6b21a8; color: #e9d5ff; }
    .m-del { background: #991b1b; color: #fecaca; }
  </style>
</head>
<body>
  <div class="wrap">
    <div class="header">
      <div>
        <h1>CampusConnect ASP.NET Core REST API (v5.0.0)</h1>
        <div class="sub">Running on .NET {{WebUtility.HtmlEncode(Environment.Version.ToString())}} &bull; EF Core 10 SQLite (WAL) &bull; RBAC + Uploads + SSE + TOTP 2FA &bull; {{endpoints.Length}} Endpoints</div>
      </div>
      <div class="actions">
        <a class="btn alt" href="/api/docs?format=json">Raw JSON</a>
        <a class="btn alt" href="/api/health">Health Check</a>
        <a class="btn" href="/">Open App</a>
      </div>
    </div>
    <div class="status" id="liveHealth">Checking live server health...</div>
    <div class="table-wrap">
      <table>
        <thead><tr><th>Method</th><th>Route</th><th>Domain</th><th>Description</th></tr></thead>
        <tbody>{{rows}}</tbody>
      </table>
    </div>
  </div>
  <script>
    fetch('/api/health').then(r => r.json()).then(d => {
      const c = d.counts || {};
      document.getElementById('liveHealth').textContent =
        'Status: ' + d.status.toUpperCase() + ' | ' + d.framework +
        ' | Uptime: ' + d.uptimeSeconds + 's | Users: ' + c.users +
        ', Posts: ' + c.posts + ', Comments: ' + c.comments +
        ', Marketplace: ' + c.marketplace + ', Orders: ' + c.orders;
    }).catch(() => {
      document.getElementById('liveHealth').textContent = 'Health check unreachable.';
    });
  </script>
</body>
</html>
""";
    }
}
