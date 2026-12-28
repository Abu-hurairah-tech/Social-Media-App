using CampusConnect.Api.Data;
using Microsoft.AspNetCore.Mvc;

namespace CampusConnect.Api.Controllers;

[ApiController]
[Route("api")]
public sealed class SystemController : ControllerBase
{
    private static readonly DateTime StartedAtUtc = DateTime.UtcNow;
    private readonly JsonDataStore _store;

    public SystemController(JsonDataStore store)
    {
        _store = store;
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
            orders = db.Orders.Count
        });

        return Ok(new
        {
            status = "healthy",
            service = "CampusConnect.Api",
            framework = $".NET {Environment.Version}",
            uptimeSeconds = Math.Round((DateTime.UtcNow - StartedAtUtc).TotalSeconds, 1),
            timestamp = DateTime.UtcNow.ToString("O"),
            counts
        });
    }

    [HttpGet("bootstrap")]
    public async Task<IActionResult> Bootstrap()
    {
        var snapshot = await _store.GetBootstrapAsync();
        return Ok(snapshot);
    }

    [HttpPost("system/reset")]
    public async Task<IActionResult> Reset()
    {
        var snapshot = await _store.ResetToSeedAsync();
        return Ok(snapshot);
    }

    [HttpGet("docs")]
    public IActionResult Docs()
    {
        return Ok(new
        {
            name = "CampusConnect ASP.NET Core REST API",
            version = "v2.0.0",
            framework = $".NET {Environment.Version}",
            auth = "HS256 Bearer JWT (PBKDF2-SHA256 password hashing)",
            endpoints = new[]
            {
                new { method = "GET", route = "/api/health", description = "Service health, .NET runtime version, uptime, and entity counts" },
                new { method = "GET", route = "/api/bootstrap", description = "Full sanitized database snapshot across all 10 domain collections" },
                new { method = "POST", route = "/api/system/reset", description = "Reset JSON database back to default academic seed data" },
                new { method = "POST", route = "/api/auth/login", description = "Authenticate by email or studentId + password, returns HS256 JWT" },
                new { method = "POST", route = "/api/auth/register", description = "Register a new student account and issue HS256 JWT" },
                new { method = "POST", route = "/api/auth/demo-token", description = "Issue a JWT for an existing seeded/demo userId" },
                new { method = "GET", route = "/api/auth/me", description = "Return authenticated user profile (requires Bearer JWT)" },
                new { method = "GET", route = "/api/users?q=&major=", description = "Search registered student directory" },
                new { method = "GET", route = "/api/users/{id}", description = "Fetch single user profile" },
                new { method = "PUT", route = "/api/users/{id}", description = "Update academic profile fields" },
                new { method = "GET", route = "/api/posts?userId=&category=&groupId=", description = "List coursework posts (newest first)" },
                new { method = "GET", route = "/api/posts/{id}", description = "Fetch single post" },
                new { method = "POST", route = "/api/posts", description = "Create coursework post" },
                new { method = "DELETE", route = "/api/posts/{id}", description = "Delete post and associated comments" },
                new { method = "POST", route = "/api/posts/{id}/reactions", description = "Toggle exclusive user reaction (like/heart/celebrate/idea/thinking)" },
                new { method = "GET", route = "/api/posts/{id}/comments", description = "List comments for post (chronological)" },
                new { method = "POST", route = "/api/posts/{id}/comments", description = "Add root or nested reply comment" },
                new { method = "POST", route = "/api/posts/{id}/share", description = "Increment shares and optionally create quoted feed/group post" },
                new { method = "GET", route = "/api/friends?userId=", description = "List connected peers" },
                new { method = "GET", route = "/api/friends/requests?userId=", description = "List pending incoming & outgoing requests" },
                new { method = "POST", route = "/api/friends/requests", description = "Send friend request" },
                new { method = "POST", route = "/api/friends/requests/{requestId}/respond", description = "Accept or decline a friend request" },
                new { method = "DELETE", route = "/api/friends/{targetUserId}", description = "Remove mutual friend connection" },
                new { method = "GET", route = "/api/chat/conversations?userId=", description = "List conversations for current user" },
                new { method = "POST", route = "/api/chat/conversations", description = "Get existing or start new direct conversation" },
                new { method = "GET", route = "/api/chat/conversations/{roomId}/messages", description = "List messages in conversation" },
                new { method = "POST", route = "/api/chat/conversations/{roomId}/messages", description = "Append message to conversation" },
                new { method = "POST", route = "/api/chat/conversations/{roomId}/read", description = "Mark conversation as read" },
                new { method = "GET", route = "/api/groups", description = "List study groups" },
                new { method = "GET", route = "/api/groups/{id}", description = "Get study group details" },
                new { method = "GET", route = "/api/groups/{id}/posts", description = "List posts in a study group" },
                new { method = "POST", route = "/api/groups", description = "Create study group" },
                new { method = "POST", route = "/api/groups/{id}/membership", description = "Toggle join/leave group membership" },
                new { method = "GET", route = "/api/marketplace?category=", description = "List marketplace items" },
                new { method = "GET", route = "/api/marketplace/{id}", description = "Get marketplace item details" },
                new { method = "POST", route = "/api/marketplace", description = "Create marketplace listing" },
                new { method = "PATCH", route = "/api/marketplace/{id}/status", description = "Update listing status (available/sold)" },
                new { method = "GET", route = "/api/ads?activeOnly=&placement=", description = "List ad campaigns" },
                new { method = "POST", route = "/api/ads", description = "Create ad campaign" },
                new { method = "POST", route = "/api/ads/{id}/impression", description = "Record ad impression" },
                new { method = "POST", route = "/api/ads/{id}/click", description = "Record ad click and spend increment" },
                new { method = "GET", route = "/api/orders?userId=", description = "List order history for user" },
                new { method = "POST", route = "/api/orders", description = "Complete checkout, mark items sold, or fund ad campaign" }
            }
        });
    }
}
