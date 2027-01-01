using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading.Channels;

namespace CampusConnect.Api.Services;

public sealed record RealtimeEvent(string EventType, string JsonPayload, DateTimeOffset Timestamp);

/// <summary>
/// Zero-dependency in-process Server-Sent Events (SSE) hub for real-time push updates
/// (new comments, reactions, posts, shares, direct messages, notifications, and friend requests).
/// </summary>
public sealed class RealtimeEventBus
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly ConcurrentDictionary<Guid, ClientSubscription> _clients = new();

    public int ConnectedCount => _clients.Count;

    public (Guid ClientId, ChannelReader<RealtimeEvent> Reader) Subscribe(string? userId)
    {
        var id = Guid.NewGuid();
        var channel = Channel.CreateBounded<RealtimeEvent>(new BoundedChannelOptions(128)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        });

        _clients[id] = new ClientSubscription(id, userId, channel);
        return (id, channel.Reader);
    }

    public void Unsubscribe(Guid clientId)
    {
        if (_clients.TryRemove(clientId, out var sub))
        {
            sub.Channel.Writer.TryComplete();
        }
    }

    /// <summary>
    /// Broadcasts an event to all connected clients, or to a specific user when targetUserId is provided.
    /// </summary>
    public void Broadcast(string eventType, object? payload, string? targetUserId = null)
    {
        if (_clients.IsEmpty) return;

        var json = JsonSerializer.Serialize(payload ?? new { }, JsonOptions);
        var evt = new RealtimeEvent(eventType, json, DateTimeOffset.UtcNow);

        foreach (var kv in _clients)
        {
            var sub = kv.Value;
            if (!string.IsNullOrWhiteSpace(targetUserId) &&
                !string.Equals(sub.UserId, targetUserId, StringComparison.Ordinal))
            {
                continue;
            }

            sub.Channel.Writer.TryWrite(evt);
        }
    }

    /// <summary>
    /// Broadcasts an event to a specific set of user IDs (e.g. participants of a chat conversation).
    /// </summary>
    public void BroadcastToUsers(string eventType, object? payload, IEnumerable<string> userIds)
    {
        if (_clients.IsEmpty) return;

        var targets = new HashSet<string>(userIds.Where(u => !string.IsNullOrWhiteSpace(u)), StringComparer.Ordinal);
        if (targets.Count == 0) return;

        var json = JsonSerializer.Serialize(payload ?? new { }, JsonOptions);
        var evt = new RealtimeEvent(eventType, json, DateTimeOffset.UtcNow);

        foreach (var kv in _clients)
        {
            var sub = kv.Value;
            if (!string.IsNullOrWhiteSpace(sub.UserId) && targets.Contains(sub.UserId))
            {
                sub.Channel.Writer.TryWrite(evt);
            }
        }
    }

    private sealed record ClientSubscription(Guid Id, string? UserId, Channel<RealtimeEvent> Channel);
}
