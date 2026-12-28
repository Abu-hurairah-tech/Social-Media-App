using CampusConnect.Api.Data;
using CampusConnect.Api.Models;
using CampusConnect.Api.Security;
using Microsoft.AspNetCore.Mvc;

namespace CampusConnect.Api.Controllers;

[ApiController]
[Route("api/chat")]
public sealed class ChatController : ControllerBase
{
    private readonly JsonDataStore _store;

    public ChatController(JsonDataStore store)
    {
        _store = store;
    }

    [HttpGet("conversations")]
    public async Task<IActionResult> GetConversations([FromQuery] string? userId)
    {
        var currentUserId = !string.IsNullOrWhiteSpace(userId) ? userId.Trim() : HttpContext.GetCurrentUserId();
        var rooms = await _store.ReadAsync(db =>
            db.Conversations
                .Where(c => c.Participants.Contains(currentUserId))
                .OrderByDescending(c => c.LastMessageTimestamp)
                .ToList());

        return Ok(rooms);
    }

    [HttpPost("conversations")]
    public async Task<IActionResult> StartOrGetConversation([FromBody] StartConversationRequest request)
    {
        var currentUserId = !string.IsNullOrWhiteSpace(request.CurrentUserId)
            ? request.CurrentUserId.Trim()
            : HttpContext.GetCurrentUserId();
        var targetUserId = request.TargetUserId?.Trim();

        if (string.IsNullOrWhiteSpace(targetUserId) || targetUserId == currentUserId)
        {
            var first = await _store.ReadAsync(db =>
                db.Conversations.FirstOrDefault(c => c.Participants.Contains(currentUserId)));
            return first is null ? BadRequest(new { message = "Invalid targetUserId." }) : Ok(first);
        }

        var room = await _store.MutateAsync<ConversationEntity>(db =>
        {
            var existing = db.Conversations.FirstOrDefault(c =>
                c.Participants.Contains(currentUserId) && c.Participants.Contains(targetUserId));
            if (existing is not null) return existing;

            var target = db.Users.FirstOrDefault(u => u.Id == targetUserId);
            var roomId = !string.IsNullOrWhiteSpace(request.Id) && !db.Conversations.Any(c => c.Id == request.Id)
                ? request.Id.Trim()
                : $"room_{Guid.NewGuid().ToString("N")[..8]}";
            var now = DateTime.UtcNow.ToString("O");

            var created = new ConversationEntity
            {
                Id = roomId,
                Type = "direct",
                Participants = new List<string> { currentUserId, targetUserId },
                Name = target?.Name ?? "Study Peer",
                LastMessage = "Started a new academic conversation.",
                LastMessageSnippet = "Started a new academic conversation.",
                LastMessageTimestamp = now,
                UnreadCount = 0
            };

            db.Conversations.Insert(0, created);
            return created;
        });

        return Ok(room);
    }

    [HttpGet("conversations/{roomId}/messages")]
    public async Task<IActionResult> GetMessages(string roomId)
    {
        var messages = await _store.ReadAsync(db =>
            db.Messages.Where(m => m.ConversationId == roomId).OrderBy(m => m.Timestamp).ToList());
        return Ok(messages);
    }

    [HttpPost("conversations/{roomId}/messages")]
    public async Task<IActionResult> SendMessage(string roomId, [FromBody] SendMessageRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Text))
            return BadRequest(new { message = "Message text cannot be empty." });

        var senderId = !string.IsNullOrWhiteSpace(request.SenderId)
            ? request.SenderId.Trim()
            : HttpContext.GetCurrentUserId();

        var message = await _store.MutateAsync<MessageEntity?>(db =>
        {
            var conv = db.Conversations.FirstOrDefault(c => c.Id == roomId);
            if (conv is null) return null;

            var now = DateTime.UtcNow.ToString("O");
            var msgId = !string.IsNullOrWhiteSpace(request.Id) && !db.Messages.Any(m => m.Id == request.Id)
                ? request.Id.Trim()
                : $"m_{Guid.NewGuid().ToString("N")[..10]}";

            var cleanText = request.Text.Trim();
            var msg = new MessageEntity
            {
                Id = msgId,
                ConversationId = roomId,
                SenderId = senderId,
                Text = cleanText,
                Timestamp = now
            };

            db.Messages.Add(msg);
            conv.LastMessage = cleanText;
            conv.LastMessageSnippet = cleanText;
            conv.LastMessageTimestamp = now;
            return msg;
        });

        if (message is null)
            return NotFound(new { message = $"Conversation '{roomId}' not found." });

        return StatusCode(StatusCodes.Status201Created, message);
    }

    [HttpPost("conversations/{roomId}/read")]
    public async Task<IActionResult> MarkRead(string roomId)
    {
        var ok = await _store.MutateAsync<bool>(db =>
        {
            var conv = db.Conversations.FirstOrDefault(c => c.Id == roomId);
            if (conv is null) return false;
            conv.UnreadCount = 0;
            return true;
        });

        if (!ok) return NotFound(new { message = $"Conversation '{roomId}' not found." });
        return Ok(new { roomId, unreadCount = 0 });
    }
}
