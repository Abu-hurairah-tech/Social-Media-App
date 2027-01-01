using CampusConnect.Api.Data;
using CampusConnect.Api.Models;
using CampusConnect.Api.Security;
using CampusConnect.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace CampusConnect.Api.Controllers;

[ApiController]
[Route("api/friends")]
public sealed class FriendsController : ControllerBase
{
    private readonly JsonDataStore _store;
    private readonly RealtimeEventBus _events;

    public FriendsController(JsonDataStore store, RealtimeEventBus events)
    {
        _store = store;
        _events = events;
    }

    [HttpGet]
    public async Task<IActionResult> GetFriends([FromQuery] string? userId)
    {
        var targetUserId = !string.IsNullOrWhiteSpace(userId) ? userId.Trim() : HttpContext.GetCurrentUserId();
        var friends = await _store.ReadAsync(db =>
        {
            var user = db.Users.FirstOrDefault(u => u.Id == targetUserId);
            if (user is null) return new List<UserDto>();
            return db.Users
                .Where(u => user.Friends.Contains(u.Id))
                .Select(UserDto.FromEntity)
                .ToList();
        });

        return Ok(friends);
    }

    [HttpGet("requests")]
    public async Task<IActionResult> GetRequests([FromQuery] string? userId)
    {
        var currentUserId = !string.IsNullOrWhiteSpace(userId) ? userId.Trim() : HttpContext.GetCurrentUserId();
        var result = await _store.ReadAsync(db => new
        {
            incoming = db.FriendRequests
                .Where(fr => fr.ReceiverId == currentUserId && fr.Status == "pending")
                .Select(fr => fr.Clone())
                .ToList(),
            outgoing = db.FriendRequests
                .Where(fr => fr.SenderId == currentUserId && fr.Status == "pending")
                .Select(fr => fr.Clone())
                .ToList()
        });

        return Ok(result);
    }

    [HttpPost("requests")]
    public async Task<IActionResult> SendRequest([FromBody] FriendRequestCreateDto request)
    {
        if (HttpContext.IsSpoofingAttempt(request.SenderId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Cannot send a friend request on behalf of another user." });
        }

        var senderId = HttpContext.ResolveActorUserId(request.SenderId);
        var targetId = request.TargetUserId?.Trim();

        if (string.IsNullOrWhiteSpace(targetId) || senderId == targetId)
            return BadRequest(new { message = "Invalid targetUserId." });

        var outcome = await _store.MutateAsync<(int Status, string? Error, FriendRequestEntity? Entity, NotificationEntity? Notification)>(db =>
        {
            var sender = db.Users.FirstOrDefault(u => u.Id == senderId);
            var target = db.Users.FirstOrDefault(u => u.Id == targetId);
            if (sender is null || target is null)
                return (StatusCodes.Status404NotFound, "Sender or target user not found.", null, null);

            if (sender.Friends.Contains(targetId))
                return (StatusCodes.Status409Conflict, "Users are already connected.", null, null);

            var existing = db.FriendRequests.FirstOrDefault(fr =>
                fr.Status == "pending" &&
                ((fr.SenderId == senderId && fr.ReceiverId == targetId) ||
                 (fr.SenderId == targetId && fr.ReceiverId == senderId)));

            if (existing is not null)
                return (StatusCodes.Status409Conflict, "A pending friend request already exists.", null, null);

            var reqId = !string.IsNullOrWhiteSpace(request.Id) && !db.FriendRequests.Any(r => r.Id == request.Id.Trim())
                ? InputSanitizer.ClampText(request.Id, 64)
                : $"fr_{Guid.NewGuid().ToString("N")[..8]}";

            var entity = new FriendRequestEntity
            {
                Id = reqId,
                SenderId = senderId,
                ReceiverId = targetId,
                Status = "pending",
                CreatedAt = DateTime.UtcNow.ToString("O")
            };

            db.FriendRequests.Add(entity);
            var notif = JsonDataStore.AddNotificationUnsafe(
                db,
                targetId,
                senderId,
                sender.Name,
                "connection",
                "sent you a connection request.",
                "pages/friends.html");
            return (StatusCodes.Status201Created, null, entity.Clone(), notif);
        });

        if (outcome.Status != StatusCodes.Status201Created)
            return StatusCode(outcome.Status, new { message = outcome.Error });

        if (outcome.Notification is not null)
            _events.Broadcast("notification:created", outcome.Notification, outcome.Notification.UserId);
        _events.BroadcastToUsers("friends:updated", new { type = "request_sent", request = outcome.Entity }, new[] { senderId, targetId });

        return StatusCode(StatusCodes.Status201Created, outcome.Entity);
    }

    [HttpPost("requests/{requestId}/respond")]
    public async Task<IActionResult> Respond(string requestId, [FromBody] FriendRequestRespondDto request)
    {
        var rawAction = request.Action?.Trim().ToLowerInvariant();
        if (rawAction != "accept" && rawAction != "decline")
        {
            return BadRequest(new { message = "Action must be either 'accept' or 'decline'." });
        }

        var actorId = HttpContext.ResolveActorUserId();
        var outcome = await _store.MutateAsync<(int Status, string? Error, FriendRequestEntity? Entity, NotificationEntity? Notification)>(db =>
        {
            var req = db.FriendRequests.FirstOrDefault(fr => fr.Id == requestId);
            if (req is null || req.Status != "pending")
                return (StatusCodes.Status404NotFound, $"Pending friend request '{requestId}' not found.", null, null);

            if (!string.Equals(req.ReceiverId, actorId, StringComparison.Ordinal))
                return (StatusCodes.Status403Forbidden, "Only the recipient can respond to this friend request.", null, null);

            NotificationEntity? notif = null;
            if (rawAction == "accept")
            {
                req.Status = "accepted";
                var sender = db.Users.FirstOrDefault(u => u.Id == req.SenderId);
                var receiver = db.Users.FirstOrDefault(u => u.Id == req.ReceiverId);
                if (sender is not null && !sender.Friends.Contains(req.ReceiverId))
                    sender.Friends.Add(req.ReceiverId);
                if (receiver is not null && !receiver.Friends.Contains(req.SenderId))
                    receiver.Friends.Add(req.SenderId);

                if (receiver is not null)
                {
                    notif = JsonDataStore.AddNotificationUnsafe(
                        db,
                        req.SenderId,
                        receiver.Id,
                        receiver.Name,
                        "connection",
                        "accepted your connection request.",
                        "pages/friends.html");
                }
            }
            else
            {
                req.Status = "declined";
            }

            return (StatusCodes.Status200OK, null, req.Clone(), notif);
        });

        if (outcome.Status != StatusCodes.Status200OK)
            return StatusCode(outcome.Status, new { message = outcome.Error });

        if (outcome.Notification is not null)
            _events.Broadcast("notification:created", outcome.Notification, outcome.Notification.UserId);
        if (outcome.Entity is not null)
            _events.BroadcastToUsers("friends:updated", new { type = "request_responded", action = rawAction, request = outcome.Entity }, new[] { outcome.Entity.SenderId, outcome.Entity.ReceiverId });

        return Ok(outcome.Entity);
    }

    [HttpDelete("requests/{requestId}")]
    public async Task<IActionResult> CancelRequest(string requestId)
    {
        var actorId = HttpContext.ResolveActorUserId();
        var outcome = await _store.MutateAsync<(int Status, string? Error)>(db =>
        {
            var req = db.FriendRequests.FirstOrDefault(fr => fr.Id == requestId);
            if (req is null)
                return (StatusCodes.Status404NotFound, $"Friend request '{requestId}' not found.");

            if (!string.Equals(req.SenderId, actorId, StringComparison.Ordinal) &&
                !string.Equals(req.ReceiverId, actorId, StringComparison.Ordinal))
            {
                return (StatusCodes.Status403Forbidden, "Only the sender or recipient can remove this friend request.");
            }

            db.FriendRequests.Remove(req);
            return (StatusCodes.Status200OK, null);
        });

        if (outcome.Status != StatusCodes.Status200OK)
            return StatusCode(outcome.Status, new { message = outcome.Error });

        return Ok(new { deleted = true, requestId });
    }

    [HttpDelete("{targetUserId}")]
    public async Task<IActionResult> RemoveFriend(string targetUserId)
    {
        var currentUserId = HttpContext.GetCurrentUserId();
        var ok = await _store.MutateAsync<bool>(db =>
        {
            var current = db.Users.FirstOrDefault(u => u.Id == currentUserId);
            var target = db.Users.FirstOrDefault(u => u.Id == targetUserId);
            if (current is null || target is null) return false;

            current.Friends.Remove(targetUserId);
            target.Friends.Remove(currentUserId);
            return true;
        });

        if (!ok) return NotFound(new { message = "User not found." });
        return Ok(new { removed = true, targetUserId });
    }
}
