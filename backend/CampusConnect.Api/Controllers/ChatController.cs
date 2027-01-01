using CampusConnect.Api.Data;
using CampusConnect.Api.Models;
using CampusConnect.Api.Security;
using CampusConnect.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace CampusConnect.Api.Controllers;

[ApiController]
[Route("api/chat")]
public sealed class ChatController : ControllerBase
{
    private readonly JsonDataStore _store;
    private readonly RealtimeEventBus _events;

    public ChatController(JsonDataStore store, RealtimeEventBus events)
    {
        _store = store;
        _events = events;
    }

    [HttpGet("conversations")]
    public async Task<IActionResult> GetConversations([FromQuery] string? userId)
    {
        var currentUserId = !string.IsNullOrWhiteSpace(userId) ? userId.Trim() : HttpContext.ResolveActorUserId();
        var rooms = await _store.ReadAsync(db =>
            db.Conversations
                .Where(c => c.Participants.Contains(currentUserId))
                .OrderByDescending(c => c.LastMessageTimestamp)
                .Select(c => c.CloneForUser(currentUserId))
                .ToList());

        return Ok(rooms);
    }

    [HttpPost("conversations")]
    public async Task<IActionResult> StartOrGetConversation([FromBody] StartConversationRequest request)
    {
        if (HttpContext.IsSpoofingAttempt(request.CurrentUserId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Cannot create a conversation on behalf of another user." });
        }

        var currentUserId = HttpContext.ResolveActorUserId(request.CurrentUserId);
        var targetUserId = request.TargetUserId?.Trim();

        if (string.IsNullOrWhiteSpace(targetUserId) || targetUserId == currentUserId)
        {
            var first = await _store.ReadAsync(db =>
                db.Conversations.FirstOrDefault(c => c.Participants.Contains(currentUserId))?.CloneForUser(currentUserId));
            return first is null ? BadRequest(new { message = "Invalid targetUserId." }) : Ok(first);
        }

        var outcome = await _store.MutateAsync<(int Status, string? Error, ConversationEntity? Room)>(db =>
        {
            var target = db.Users.FirstOrDefault(u => u.Id == targetUserId);
            if (target is null)
                return (StatusCodes.Status404NotFound, $"Target user '{targetUserId}' not found.", null);

            var existing = db.Conversations.FirstOrDefault(c =>
                c.Participants.Contains(currentUserId) && c.Participants.Contains(targetUserId));
            if (existing is not null)
                return (StatusCodes.Status200OK, null, existing.CloneForUser(currentUserId));

            var roomId = !string.IsNullOrWhiteSpace(request.Id) && !db.Conversations.Any(c => c.Id == request.Id.Trim())
                ? InputSanitizer.ClampText(request.Id, 64)
                : $"room_{Guid.NewGuid().ToString("N")[..8]}";
            var now = DateTime.UtcNow.ToString("O");

            var created = new ConversationEntity
            {
                Id = roomId,
                Type = "direct",
                Participants = new List<string> { currentUserId, targetUserId },
                Name = target.Name,
                LastMessage = "Started a new academic conversation.",
                LastMessageSnippet = "Started a new academic conversation.",
                LastMessageTimestamp = now,
                UnreadCount = 0,
                UnreadByUser = new Dictionary<string, int>
                {
                    [currentUserId] = 0,
                    [targetUserId] = 0
                }
            };

            db.Conversations.Insert(0, created);
            return (StatusCodes.Status200OK, null, created.CloneForUser(currentUserId));
        });

        if (outcome.Status != StatusCodes.Status200OK)
            return StatusCode(outcome.Status, new { message = outcome.Error });

        return Ok(outcome.Room);
    }

    [HttpGet("conversations/{roomId}/messages")]
    public async Task<IActionResult> GetMessages(string roomId)
    {
        var actorId = HttpContext.ResolveActorUserId();
        var outcome = await _store.ReadAsync<(int Status, string? Error, List<MessageEntity>? Messages)>(db =>
        {
            var conv = db.Conversations.FirstOrDefault(c => c.Id == roomId);
            if (conv is null)
                return (StatusCodes.Status404NotFound, $"Conversation '{roomId}' not found.", null);

            if (!conv.Participants.Contains(actorId))
                return (StatusCodes.Status403Forbidden, "You are not a participant in this conversation.", null);

            var list = db.Messages
                .Where(m => m.ConversationId == roomId)
                .OrderBy(m => m.Timestamp)
                .Select(m => m.Clone())
                .ToList();
            return (StatusCodes.Status200OK, null, list);
        });

        if (outcome.Status != StatusCodes.Status200OK)
            return StatusCode(outcome.Status, new { message = outcome.Error });

        return Ok(outcome.Messages);
    }

    [HttpPost("conversations/{roomId}/messages")]
    public async Task<IActionResult> SendMessage(string roomId, [FromBody] SendMessageRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Text))
            return BadRequest(new { message = "Message text cannot be empty." });

        var actorId = HttpContext.ResolveActorUserId();
        var outcome = await _store.MutateAsync<(int Status, string? Error, MessageEntity? Message, List<string> Participants, string? LastMessageSnippet, string? LastMessageTimestamp)>(db =>
        {
            var conv = db.Conversations.FirstOrDefault(c => c.Id == roomId);
            if (conv is null)
                return (StatusCodes.Status404NotFound, $"Conversation '{roomId}' not found.", null, new List<string>(), null, null);

            if (!conv.Participants.Contains(actorId))
                return (StatusCodes.Status403Forbidden, "You are not a participant in this conversation.", null, new List<string>(), null, null);

            // Allow senderId to be either the caller or another room participant (supports simulated peer auto-reply)
            var requestedSender = request.SenderId?.Trim();
            var senderId = !string.IsNullOrWhiteSpace(requestedSender) && conv.Participants.Contains(requestedSender)
                ? requestedSender
                : actorId;

            if (!string.IsNullOrWhiteSpace(requestedSender) && !conv.Participants.Contains(requestedSender))
                return (StatusCodes.Status403Forbidden, "Sender must be a participant in this conversation.", null, new List<string>(), null, null);

            var now = DateTime.UtcNow.ToString("O");
            var msgId = !string.IsNullOrWhiteSpace(request.Id) && !db.Messages.Any(m => m.Id == request.Id.Trim())
                ? InputSanitizer.ClampText(request.Id, 64)
                : $"m_{Guid.NewGuid().ToString("N")[..10]}";

            var cleanText = InputSanitizer.ClampText(request.Text, 4000);
            var msg = new MessageEntity
            {
                Id = msgId,
                ConversationId = roomId,
                SenderId = senderId,
                Text = cleanText,
                ReadBy = new List<string> { senderId },
                Timestamp = now
            };

            db.Messages.Add(msg);
            conv.LastMessage = cleanText;
            conv.LastMessageSnippet = cleanText.Length > 140 ? cleanText[..140] : cleanText;
            conv.LastMessageTimestamp = now;

            conv.UnreadByUser ??= new Dictionary<string, int>();
            foreach (var participant in conv.Participants)
            {
                if (participant == senderId)
                {
                    if (!conv.UnreadByUser.ContainsKey(participant))
                        conv.UnreadByUser[participant] = 0;
                }
                else
                {
                    conv.UnreadByUser[participant] = conv.UnreadByUser.GetValueOrDefault(participant) + 1;
                }
            }
            conv.UnreadCount = conv.UnreadByUser.GetValueOrDefault(actorId);

            return (StatusCodes.Status201Created, null, msg.Clone(), new List<string>(conv.Participants), conv.LastMessageSnippet, conv.LastMessageTimestamp);
        });

        if (outcome.Status != StatusCodes.Status201Created)
            return StatusCode(outcome.Status, new { message = outcome.Error });

        _events.BroadcastToUsers("chat:message", new
        {
            roomId,
            message = outcome.Message,
            lastMessageSnippet = outcome.LastMessageSnippet,
            lastMessageTimestamp = outcome.LastMessageTimestamp
        }, outcome.Participants);

        return StatusCode(StatusCodes.Status201Created, outcome.Message);
    }

    [HttpPost("conversations/{roomId}/typing")]
    public async Task<IActionResult> SendTyping(string roomId, [FromBody] ChatTypingRequest? request)
    {
        var actorId = HttpContext.ResolveActorUserId();
        var outcome = await _store.ReadAsync<(int Status, string? Error, string UserName, List<string> Recipients)>(db =>
        {
            var conv = db.Conversations.FirstOrDefault(c => c.Id == roomId);
            if (conv is null)
                return (StatusCodes.Status404NotFound, $"Conversation '{roomId}' not found.", string.Empty, new());
            if (!conv.Participants.Contains(actorId))
                return (StatusCodes.Status403Forbidden, "You are not a participant in this conversation.", string.Empty, new());

            var actor = db.Users.FirstOrDefault(u => u.Id == actorId);
            var recipients = conv.Participants.Where(p => !string.Equals(p, actorId, StringComparison.Ordinal)).ToList();
            return (StatusCodes.Status200OK, null, actor?.Name ?? "Peer", recipients);
        });

        if (outcome.Status != StatusCodes.Status200OK)
            return StatusCode(outcome.Status, new { message = outcome.Error });

        _events.BroadcastToUsers("chat:typing", new
        {
            roomId,
            userId = actorId,
            userName = outcome.UserName,
            isTyping = request?.IsTyping ?? true
        }, outcome.Recipients);

        return Ok(new { ok = true });
    }

    [HttpPost("conversations/{roomId}/read")]
    public async Task<IActionResult> MarkRead(string roomId)
    {
        var actorId = HttpContext.ResolveActorUserId();
        var outcome = await _store.MutateAsync<(int Status, string? Error, List<string> Participants)>(db =>
        {
            var conv = db.Conversations.FirstOrDefault(c => c.Id == roomId);
            if (conv is null)
                return (StatusCodes.Status404NotFound, $"Conversation '{roomId}' not found.", new());

            if (!conv.Participants.Contains(actorId))
                return (StatusCodes.Status403Forbidden, "You are not a participant in this conversation.", new());

            conv.UnreadByUser ??= new Dictionary<string, int>();
            conv.UnreadByUser[actorId] = 0;
            conv.UnreadCount = 0;

            foreach (var msg in db.Messages.Where(m => m.ConversationId == roomId))
            {
                msg.ReadBy ??= new List<string>();
                if (!msg.ReadBy.Contains(actorId, StringComparer.Ordinal))
                    msg.ReadBy.Add(actorId);
            }

            return (StatusCodes.Status200OK, null, new List<string>(conv.Participants));
        });

        if (outcome.Status != StatusCodes.Status200OK)
            return StatusCode(outcome.Status, new { message = outcome.Error });

        _events.BroadcastToUsers("chat:read", new
        {
            roomId,
            readerId = actorId,
            readAt = DateTime.UtcNow.ToString("O")
        }, outcome.Participants);

        return Ok(new { roomId, unreadCount = 0, readAt = DateTime.UtcNow.ToString("O") });
    }
}
