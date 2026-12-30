using CampusConnect.Api.Data;
using CampusConnect.Api.Models;
using CampusConnect.Api.Security;
using Microsoft.AspNetCore.Mvc;

namespace CampusConnect.Api.Controllers;

[ApiController]
[Route("api/orders")]
public sealed class OrdersController : ControllerBase
{
    private readonly JsonDataStore _store;

    public OrdersController(JsonDataStore store)
    {
        _store = store;
    }

    [HttpGet]
    public async Task<IActionResult> GetOrders([FromQuery] string? userId)
    {
        var currentUserId = !string.IsNullOrWhiteSpace(userId) ? userId.Trim() : HttpContext.ResolveActorUserId();
        var orders = await _store.ReadAsync(db =>
            db.Orders
                .Where(o => o.UserId == currentUserId)
                .OrderByDescending(o => o.CreatedAt)
                .Select(o => o.Clone())
                .ToList());
        return Ok(orders);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(string id)
    {
        var actorId = HttpContext.ResolveActorUserId();
        var outcome = await _store.ReadAsync<(int Status, string? Error, OrderEntity? Order)>(db =>
        {
            var order = db.Orders.FirstOrDefault(o =>
                string.Equals(o.Id, id, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(o.TransactionId, id, StringComparison.OrdinalIgnoreCase));
            if (order is null)
                return (StatusCodes.Status404NotFound, $"Order '{id}' not found.", null);

            if (!string.Equals(order.UserId, actorId, StringComparison.Ordinal))
                return (StatusCodes.Status403Forbidden, "You can only view your own order receipts.", null);

            return (StatusCodes.Status200OK, null, order.Clone());
        });

        if (outcome.Status != StatusCodes.Status200OK)
            return StatusCode(outcome.Status, new { message = outcome.Error });

        return Ok(outcome.Order);
    }

    [HttpPost]
    public async Task<IActionResult> CreateOrder([FromBody] CreateOrderRequest request)
    {
        if (HttpContext.IsSpoofingAttempt(request.UserId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Cannot create an order on behalf of another user." });
        }

        var rawAmount = request.Amount ?? request.Total;
        if (rawAmount.HasValue && !double.IsFinite(rawAmount.Value))
        {
            return BadRequest(new { message = "Order amount must be a finite number." });
        }

        var currentUserId = HttpContext.ResolveActorUserId(request.UserId);

        var outcome = await _store.MutateAsync<(int Status, string? Error, OrderEntity? Order)>(db =>
        {
            var rawIds = request.ItemIds is { Count: > 0 }
                ? request.ItemIds
                : (!string.IsNullOrWhiteSpace(request.ItemId) ? new List<string> { request.ItemId } : new List<string>());
            var itemIds = InputSanitizer.SanitizeStringList(rawIds, maxItems: 50, maxItemLen: 64);

            var computedAmount = rawAmount;
            var resolvedTitle = request.ItemTitle;

            if (itemIds.Count > 0)
            {
                var matched = db.Marketplace.Where(i => itemIds.Contains(i.Id)).ToList();
                if (matched.Count != itemIds.Count)
                {
                    return (StatusCodes.Status404NotFound, "One or more marketplace items were not found.", null);
                }

                if (matched.Any(i => i.IsSold || string.Equals(i.Status, "sold", StringComparison.OrdinalIgnoreCase)))
                {
                    return (StatusCodes.Status409Conflict, "One or more marketplace items have already been sold.", null);
                }

                if (string.IsNullOrWhiteSpace(resolvedTitle))
                {
                    resolvedTitle = string.Join(", ", matched.Select(i => i.Title));
                }

                computedAmount ??= matched.Sum(i => i.Price);

                foreach (var item in matched)
                {
                    item.Status = "sold";
                    item.IsSold = true;
                    var buyer = db.Users.FirstOrDefault(u => u.Id == currentUserId);
                    JsonDataStore.AddNotificationUnsafe(
                        db,
                        item.SellerId,
                        currentUserId,
                        buyer?.Name ?? "A student",
                        "order",
                        $"purchased your listing: {item.Title}.",
                        "pages/marketplace.html");
                }
            }

            if (!string.IsNullOrWhiteSpace(request.AdId))
            {
                var ad = db.AdCampaigns.FirstOrDefault(a => a.Id == request.AdId.Trim());
                if (ad is null)
                {
                    return (StatusCodes.Status404NotFound, $"Ad campaign '{request.AdId}' not found.", null);
                }

                var boostAmount = InputSanitizer.SanitizeFiniteMoney(computedAmount, min: 0.0, max: 1_000_000.0, fallback: 25.0);
                ad.BudgetTotal = Math.Round(ad.BudgetTotal + boostAmount, 2);
                computedAmount = boostAmount;
                if (string.IsNullOrWhiteSpace(resolvedTitle))
                    resolvedTitle = $"Ad Campaign Boost: {ad.Title}";
            }

            if (itemIds.Count == 0 && string.IsNullOrWhiteSpace(request.AdId) && (!computedAmount.HasValue || computedAmount.Value <= 0))
            {
                return (StatusCodes.Status400BadRequest, "Order must reference a marketplace item, an ad campaign, or a positive amount.", null);
            }

            var orderId = !string.IsNullOrWhiteSpace(request.Id) && !db.Orders.Any(o => o.Id == request.Id.Trim())
                ? InputSanitizer.ClampText(request.Id, 64)
                : $"ord-{Random.Shared.Next(1000, 9999)}";
            var txnId = !string.IsNullOrWhiteSpace(request.TransactionId)
                ? InputSanitizer.ClampText(request.TransactionId, 64)
                : $"TXN-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString()[^5..]}{Random.Shared.Next(100, 999)}";

            var entity = new OrderEntity
            {
                Id = orderId,
                TransactionId = txnId,
                UserId = currentUserId,
                ItemId = request.ItemId ?? itemIds.FirstOrDefault(),
                ItemIds = itemIds,
                AdId = string.IsNullOrWhiteSpace(request.AdId) ? null : request.AdId.Trim(),
                ItemTitle = InputSanitizer.ClampText(resolvedTitle, 240, "Academic Resource Item"),
                Amount = InputSanitizer.SanitizeFiniteMoney(computedAmount, min: 0.0, max: 1_000_000.0, fallback: 0.0),
                PaymentMethod = InputSanitizer.ClampText(request.PaymentMethod, 80, "Student Campus Card"),
                DeliveryType = InputSanitizer.ClampText(request.DeliveryType, 80, "Campus Pickup"),
                Status = "Completed",
                CreatedAt = DateTime.UtcNow.ToString("O")
            };

            db.Orders.Insert(0, entity);
            return (StatusCodes.Status201Created, null, entity.Clone());
        });

        if (outcome.Status != StatusCodes.Status201Created)
            return StatusCode(outcome.Status, new { message = outcome.Error });

        return StatusCode(StatusCodes.Status201Created, outcome.Order);
    }
}
