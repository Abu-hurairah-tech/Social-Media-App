using System.Text.Json;
using CampusConnect.Api.Security;
using CampusConnect.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace CampusConnect.Api.Controllers;

[ApiController]
[Route("api/events")]
public sealed class EventsController : ControllerBase
{
    private readonly RealtimeEventBus _bus;

    public EventsController(RealtimeEventBus bus)
    {
        _bus = bus;
    }

    [HttpGet("status")]
    public IActionResult Status()
    {
        return Ok(new
        {
            ok = true,
            transport = "sse",
            connectedClients = _bus.ConnectedCount,
            serverTime = DateTime.UtcNow.ToString("O")
        });
    }

    [HttpGet("stream")]
    public async Task Stream([FromQuery] string? userId, CancellationToken cancellationToken)
    {
        var resolvedUserId = HttpContext.ResolveActorUserId(userId);

        Response.StatusCode = StatusCodes.Status200OK;
        Response.Headers["Content-Type"] = "text/event-stream; charset=utf-8";
        Response.Headers["Cache-Control"] = "no-cache, no-transform";
        Response.Headers["Connection"] = "keep-alive";
        Response.Headers["X-Accel-Buffering"] = "no";

        var (clientId, reader) = _bus.Subscribe(resolvedUserId);
        try
        {
            var connectedPayload = JsonSerializer.Serialize(new
            {
                ok = true,
                userId = resolvedUserId,
                serverTime = DateTime.UtcNow.ToString("O")
            });
            await Response.WriteAsync($"event: connected\ndata: {connectedPayload}\n\n", cancellationToken);
            await Response.Body.FlushAsync(cancellationToken);

            while (!cancellationToken.IsCancellationRequested)
            {
                using var heartbeatCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                heartbeatCts.CancelAfter(TimeSpan.FromSeconds(20));

                try
                {
                    var hasData = await reader.WaitToReadAsync(heartbeatCts.Token);
                    if (!hasData) break;

                    while (reader.TryRead(out var evt))
                    {
                        await Response.WriteAsync($"event: {evt.EventType}\ndata: {evt.JsonPayload}\n\n", cancellationToken);
                    }
                    await Response.Body.FlushAsync(cancellationToken);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    // Send SSE keepalive comment so proxies and browsers keep the connection open
                    await Response.WriteAsync(": ping\n\n", cancellationToken);
                    await Response.Body.FlushAsync(cancellationToken);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Normal client disconnect
        }
        finally
        {
            _bus.Unsubscribe(clientId);
        }
    }
}
