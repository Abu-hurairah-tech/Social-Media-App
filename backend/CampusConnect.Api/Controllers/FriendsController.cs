using CampusConnect.Api.Data;
using CampusConnect.Api.Models;
using CampusConnect.Api.Security;
using Microsoft.AspNetCore.Mvc;

namespace CampusConnect.Api.Controllers;

[ApiController]
[Route("api/friends")]
public sealed class FriendsController : ControllerBase
{
    private readonly JsonDataStore _store;

    public FriendsController(JsonDataStore store)
    {
        _store = store;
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
            incoming = db.FriendRequests.Where(fr => fr.ReceiverId == currentUserId && fr.Status == "pending").ToList(),
            outgoing = db.FriendRequests.Where(fr => fr.SenderId == currentUserId && fr.Status == "pending").ToList()
        });

        return Ok(result);
    }

    [HttpPost("requests")]
    public async Task<IActionResult> SendRequest([FromBody] FriendRequestCreateDto request)
    {
        var senderId = !string.IsNullOrWhiteSpace(request.SenderId) ? request.SenderId.Trim() : HttpContext.GetCurrentUserId();
        var targetId = request.TargetUserId?.Trim();

        if (string.IsNullOrWhiteSpace(targetId) || senderId == targetId)
            return BadRequest(new { message = "Invalid targetUserId." });

        var outcome = await _store.MutateAsync<(bool Ok, string? Error, FriendRequestEntity? Entity)>(db =>
        {
            var sender = db.Users.FirstOrDefault(u => u.Id == senderId);
            var target = db.Users.FirstOrDefault(u => u.Id == targetId);
            if (sender is null || target is null)
                return (false, "Sender or target user not found.", null);

            if (sender.Friends.Contains(targetId))
                return (false, "Users are already connected.", null);

            var existing = db.FriendRequests.FirstOrDefault(fr =>
                fr.Status == "pending" &&
                ((fr.SenderId == senderId && fr.ReceiverId == targetId) ||
                 (fr.SenderId == targetId && fr.ReceiverId == senderId)));

            if (existing is not null)
                return (false, "A pending friend request already exists.", null);

            var reqId = !string.IsNullOrWhiteSpace(request.Id) && !db.FriendRequests.Any(r => r.Id == request.Id)
                ? request.Id.Trim()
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
            return (true, null, entity);
        });

        if (!outcome.Ok)
            return Conflict(new { message = outcome.Error });

        return StatusCode(StatusCodes.Status201Created, outcome.Entity);
    }

    [HttpPost("requests/{requestId}/respond")]
    public async Task<IActionResult> Respond(string requestId, [FromBody] FriendRequestRespondDto request)
    {
        var action = string.Equals(request.Action, "accept", StringComparison.OrdinalIgnoreCase) ? "accept" : "decline";
        var updated = await _store.MutateAsync<FriendRequestEntity?>(db =>
        {
            var req = db.FriendRequests.FirstOrDefault(fr => fr.Id == requestId);
            if (req is null || req.Status != "pending") return null;

            if (action == "accept")
            {
                req.Status = "accepted";
                var sender = db.Users.FirstOrDefault(u => u.Id == req.SenderId);
                var receiver = db.Users.FirstOrDefault(u => u.Id == req.ReceiverId);
                if (sender is not null && !sender.Friends.Contains(req.ReceiverId))
                    sender.Friends.Add(req.ReceiverId);
                if (receiver is not null && !receiver.Friends.Contains(req.SenderId))
                    receiver.Friends.Add(req.SenderId);
            }
            else
            {
                req.Status = "declined";
            }

            return req;
        });

        if (updated is null)
            return NotFound(new { message = $"Pending friend request '{requestId}' not found." });

        return Ok(updated);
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
