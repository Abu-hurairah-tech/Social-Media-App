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
        var currentUserId = !string.IsNullOrWhiteSpace(userId) ? userId.Trim() : HttpContext.GetCurrentUserId();
        var orders = await _store.ReadAsync(db =>
            db.Orders.Where(o => o.UserId == currentUserId).OrderByDescending(o => o.CreatedAt).ToList());
        return Ok(orders);
    }

    [HttpPost]
    public async Task<IActionResult> CreateOrder([FromBody] CreateOrderRequest request)
    {
        var currentUserId = !string.IsNullOrWhiteSpace(request.UserId)
            ? request.UserId.Trim()
            : HttpContext.GetCurrentUserId();

        var order = await _store.MutateAsync<OrderEntity>(db =>
        {
            var itemIds = request.ItemIds is { Count: > 0 }
                ? new List<string>(request.ItemIds)
                : (!string.IsNullOrWhiteSpace(request.ItemId) ? new List<string> { request.ItemId.Trim() } : new List<string>());

            var computedAmount = request.Amount ?? request.Total;
            var resolvedTitle = request.ItemTitle;

            if (itemIds.Count > 0)
            {
                var matched = db.Marketplace.Where(i => itemIds.Contains(i.Id)).ToList();
                if (string.IsNullOrWhiteSpace(resolvedTitle) && matched.Count > 0)
                {
                    resolvedTitle = string.Join(", ", matched.Select(i => i.Title));
                }
                if (computedAmount is null)
                {
                    computedAmount = matched.Sum(i => i.Price);
                }
                foreach (var item in matched)
                {
                    item.Status = "sold";
                    item.IsSold = true;
                }
            }

            if (!string.IsNullOrWhiteSpace(request.AdId))
            {
                var ad = db.AdCampaigns.FirstOrDefault(a => a.Id == request.AdId);
                if (ad is not null)
                {
                    var boostAmount = Math.Max(0.0, computedAmount ?? 25.0);
                    ad.BudgetTotal = Math.Round(ad.BudgetTotal + boostAmount, 2);
                    if (string.IsNullOrWhiteSpace(resolvedTitle))
                        resolvedTitle = $"Ad Campaign Boost: {ad.Title}";
                }
            }

            var orderId = !string.IsNullOrWhiteSpace(request.Id) && !db.Orders.Any(o => o.Id == request.Id)
                ? request.Id.Trim()
                : $"ord-{Random.Shared.Next(1000, 9999)}";
            var txnId = !string.IsNullOrWhiteSpace(request.TransactionId)
                ? request.TransactionId.Trim()
                : $"TXN-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString()[^5..]}{Random.Shared.Next(100, 999)}";

            var entity = new OrderEntity
            {
                Id = orderId,
                TransactionId = txnId,
                UserId = currentUserId,
                ItemId = request.ItemId ?? itemIds.FirstOrDefault(),
                ItemIds = itemIds,
                AdId = request.AdId,
                ItemTitle = !string.IsNullOrWhiteSpace(resolvedTitle) ? resolvedTitle.Trim() : "Academic Resource Item",
                Amount = Math.Round(Math.Max(0.0, computedAmount ?? 0.0), 2),
                PaymentMethod = !string.IsNullOrWhiteSpace(request.PaymentMethod) ? request.PaymentMethod.Trim() : "Student Campus Card",
                DeliveryType = !string.IsNullOrWhiteSpace(request.DeliveryType) ? request.DeliveryType.Trim() : "Campus Pickup",
                Status = "Completed",
                CreatedAt = DateTime.UtcNow.ToString("O")
            };

            db.Orders.Insert(0, entity);
            return entity;
        });

        return StatusCode(StatusCodes.Status201Created, order);
    }
}
