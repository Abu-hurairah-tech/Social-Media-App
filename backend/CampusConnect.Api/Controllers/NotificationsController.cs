using CampusConnect.Api.Data;
using CampusConnect.Api.Security;
using Microsoft.AspNetCore.Mvc;

namespace CampusConnect.Api.Controllers;

[ApiController]
[Route("api/notifications")]
public sealed class NotificationsController : ControllerBase
{
    private readonly JsonDataStore _store;

    public NotificationsController(JsonDataStore store)
    {
        _store = store;
    }

    [HttpGet]
    public async Task<IActionResult> List()
    {
        var userId = HttpContext.ResolveActorUserId();
        var items = await _store.ReadAsync(db =>
            db.Notifications
                .Where(n => string.Equals(n.UserId, userId, StringComparison.Ordinal))
                .OrderByDescending(n => n.CreatedAt)
                .Select(n => n.Clone())
                .ToList());

        var unreadCount = items.Count(n => !n.IsRead);
        return Ok(new { items, unreadCount });
    }

    [HttpPost("{id}/read")]
    public async Task<IActionResult> MarkRead(string id)
    {
        var userId = HttpContext.ResolveActorUserId();
        var found = await _store.MutateAsync<bool>(db =>
        {
            var notif = db.Notifications.FirstOrDefault(n =>
                n.Id == id && string.Equals(n.UserId, userId, StringComparison.Ordinal));
            if (notif is null) return false;
            notif.IsRead = true;
            return true;
        });

        if (!found) return NotFound(new { message = "Notification not found." });
        return Ok(new { success = true, id });
    }

    [HttpPost("read-all")]
    public async Task<IActionResult> MarkAllRead()
    {
        var userId = HttpContext.ResolveActorUserId();
        var count = await _store.MutateAsync<int>(db =>
        {
            var updated = 0;
            foreach (var n in db.Notifications.Where(n => string.Equals(n.UserId, userId, StringComparison.Ordinal) && !n.IsRead))
            {
                n.IsRead = true;
                updated++;
            }
            return updated;
        });

        return Ok(new { success = true, markedRead = count });
    }
}
