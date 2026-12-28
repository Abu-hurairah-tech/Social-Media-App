using CampusConnect.Api.Data;
using CampusConnect.Api.Models;
using CampusConnect.Api.Security;
using Microsoft.AspNetCore.Mvc;

namespace CampusConnect.Api.Controllers;

[ApiController]
[Route("api/marketplace")]
public sealed class MarketplaceController : ControllerBase
{
    private readonly JsonDataStore _store;

    public MarketplaceController(JsonDataStore store)
    {
        _store = store;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] string? category)
    {
        var items = await _store.ReadAsync(db =>
        {
            IEnumerable<MarketplaceItemEntity> query = db.Marketplace;
            if (!string.IsNullOrWhiteSpace(category) && !category.Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                var cat = category.Trim();
                query = query.Where(i => i.Category.Equals(cat, StringComparison.OrdinalIgnoreCase));
            }
            return query.OrderByDescending(i => i.CreatedAt).ToList();
        });

        return Ok(items);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(string id)
    {
        var item = await _store.ReadAsync(db => db.Marketplace.FirstOrDefault(i => i.Id == id));
        if (item is null) return NotFound(new { message = $"Marketplace item '{id}' not found." });
        return Ok(item);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateMarketplaceItemRequest request)
    {
        var currentUserId = !string.IsNullOrWhiteSpace(request.SellerId)
            ? request.SellerId.Trim()
            : HttpContext.GetCurrentUserId();

        var created = await _store.MutateAsync<MarketplaceItemEntity>(db =>
        {
            var seller = db.Users.FirstOrDefault(u => u.Id == currentUserId);
            var id = !string.IsNullOrWhiteSpace(request.Id) && !db.Marketplace.Any(i => i.Id == request.Id)
                ? request.Id.Trim()
                : $"item_{Guid.NewGuid().ToString("N")[..10]}";

            var safePrice = Math.Max(0.0, request.Price ?? 0.0);

            var item = new MarketplaceItemEntity
            {
                Id = id,
                Title = !string.IsNullOrWhiteSpace(request.Title) ? request.Title.Trim() : "Academic Listing",
                Category = !string.IsNullOrWhiteSpace(request.Category) ? request.Category.Trim() : "Textbooks",
                Price = Math.Round(safePrice, 2),
                Condition = !string.IsNullOrWhiteSpace(request.Condition) ? request.Condition.Trim() : "Good",
                CourseCode = !string.IsNullOrWhiteSpace(request.CourseCode) ? request.CourseCode.Trim().ToUpperInvariant() : "GEN101",
                SellerId = currentUserId,
                SellerName = !string.IsNullOrWhiteSpace(request.SellerName) ? request.SellerName.Trim() : (seller?.Name ?? "Harry Thorne"),
                Description = request.Description?.Trim() ?? string.Empty,
                Image = !string.IsNullOrWhiteSpace(request.Image) ? request.Image.Trim() : "assets/images/project-1.svg",
                Status = "available",
                IsSold = false,
                CreatedAt = DateTime.UtcNow.ToString("O")
            };

            db.Marketplace.Insert(0, item);
            return item;
        });

        return StatusCode(StatusCodes.Status201Created, created);
    }

    [HttpPatch("{id}/status")]
    public async Task<IActionResult> UpdateStatus(string id, [FromBody] UpdateItemStatusRequest request)
    {
        var nextStatus = string.IsNullOrWhiteSpace(request.Status) ? "available" : request.Status.Trim().ToLowerInvariant();
        if (nextStatus != "available" && nextStatus != "sold") nextStatus = "available";

        var updated = await _store.MutateAsync<MarketplaceItemEntity?>(db =>
        {
            var item = db.Marketplace.FirstOrDefault(i => i.Id == id);
            if (item is null) return null;

            item.Status = nextStatus;
            item.IsSold = nextStatus == "sold";
            return item;
        });

        if (updated is null) return NotFound(new { message = $"Marketplace item '{id}' not found." });
        return Ok(updated);
    }
}
