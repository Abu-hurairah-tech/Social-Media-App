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
            return query.OrderByDescending(i => i.CreatedAt).Select(i => i.Clone()).ToList();
        });

        return Ok(items);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(string id)
    {
        var item = await _store.ReadAsync(db => db.Marketplace.FirstOrDefault(i => i.Id == id)?.Clone());
        if (item is null) return NotFound(new { message = $"Marketplace item '{id}' not found." });
        return Ok(item);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateMarketplaceItemRequest request)
    {
        if (HttpContext.IsSpoofingAttempt(request.SellerId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Cannot create a listing on behalf of another user." });
        }

        if (request.Price.HasValue && !double.IsFinite(request.Price.Value))
        {
            return BadRequest(new { message = "Price must be a finite number." });
        }

        var currentUserId = HttpContext.ResolveActorUserId(request.SellerId);
        var safePrice = InputSanitizer.SanitizeFiniteMoney(request.Price, min: 0.0, max: 100_000.0, fallback: 0.0);

        var created = await _store.MutateAsync<MarketplaceItemEntity>(db =>
        {
            var seller = db.Users.FirstOrDefault(u => u.Id == currentUserId);
            var id = !string.IsNullOrWhiteSpace(request.Id) && !db.Marketplace.Any(i => i.Id == request.Id.Trim())
                ? InputSanitizer.ClampText(request.Id, 64)
                : $"item_{Guid.NewGuid().ToString("N")[..10]}";

            var item = new MarketplaceItemEntity
            {
                Id = id,
                Title = InputSanitizer.ClampText(request.Title, 160, "Academic Listing"),
                Category = InputSanitizer.ClampText(request.Category, 40, "Textbooks"),
                Price = safePrice,
                Condition = InputSanitizer.ClampText(request.Condition, 40, "Good"),
                CourseCode = InputSanitizer.ClampText(request.CourseCode, 24, "GEN101").ToUpperInvariant(),
                SellerId = currentUserId,
                SellerName = seller?.Name ?? InputSanitizer.ClampText(request.SellerName, 120, "Student Scholar"),
                Description = InputSanitizer.ClampText(request.Description, 2000),
                Image = InputSanitizer.SanitizeSafeUrlOrPath(request.Image, "assets/images/project-1.svg"),
                Status = "available",
                IsSold = false,
                CreatedAt = DateTime.UtcNow.ToString("O")
            };

            db.Marketplace.Insert(0, item);
            return item.Clone();
        });

        return StatusCode(StatusCodes.Status201Created, created);
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> Update(string id, [FromBody] UpdateMarketplaceItemRequest request)
    {
        if (request.Price.HasValue && !double.IsFinite(request.Price.Value))
        {
            return BadRequest(new { message = "Price must be a finite number." });
        }

        var outcome = await _store.MutateAsync<(int Status, string? Error, MarketplaceItemEntity? Item)>(db =>
        {
            var item = db.Marketplace.FirstOrDefault(i => i.Id == id);
            if (item is null) return (StatusCodes.Status404NotFound, $"Marketplace item '{id}' not found.", null);
            if (!HttpContext.IsOwnerOrDemo(item.SellerId))
                return (StatusCodes.Status403Forbidden, "Only the seller can edit this listing.", null);

            if (!string.IsNullOrWhiteSpace(request.Title)) item.Title = InputSanitizer.ClampText(request.Title, 160);
            if (!string.IsNullOrWhiteSpace(request.Category)) item.Category = InputSanitizer.ClampText(request.Category, 40);
            if (request.Price.HasValue) item.Price = InputSanitizer.SanitizeFiniteMoney(request.Price, min: 0.0, max: 100_000.0);
            if (!string.IsNullOrWhiteSpace(request.Condition)) item.Condition = InputSanitizer.ClampText(request.Condition, 40);
            if (!string.IsNullOrWhiteSpace(request.CourseCode)) item.CourseCode = InputSanitizer.ClampText(request.CourseCode, 24).ToUpperInvariant();
            if (request.Description is not null) item.Description = InputSanitizer.ClampText(request.Description, 2000);
            if (request.Image is not null) item.Image = InputSanitizer.SanitizeSafeUrlOrPath(request.Image, item.Image);

            return (StatusCodes.Status200OK, null, item.Clone());
        });

        if (outcome.Status != StatusCodes.Status200OK)
            return StatusCode(outcome.Status, new { message = outcome.Error });

        return Ok(outcome.Item);
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(string id)
    {
        var outcome = await _store.MutateAsync<(int Status, string? Error)>(db =>
        {
            var item = db.Marketplace.FirstOrDefault(i => i.Id == id);
            if (item is null) return (StatusCodes.Status404NotFound, $"Marketplace item '{id}' not found.");
            if (!HttpContext.IsOwnerOrDemo(item.SellerId))
                return (StatusCodes.Status403Forbidden, "Only the seller can delete this listing.");

            db.Marketplace.Remove(item);
            return (StatusCodes.Status200OK, null);
        });

        if (outcome.Status != StatusCodes.Status200OK)
            return StatusCode(outcome.Status, new { message = outcome.Error });

        return Ok(new { deleted = true, itemId = id });
    }

    [HttpPatch("{id}/status")]
    public async Task<IActionResult> UpdateStatus(string id, [FromBody] UpdateItemStatusRequest request)
    {
        var nextStatus = string.IsNullOrWhiteSpace(request.Status) ? "available" : request.Status.Trim().ToLowerInvariant();
        if (nextStatus != "available" && nextStatus != "sold")
        {
            return BadRequest(new { message = "Status must be 'available' or 'sold'." });
        }

        var outcome = await _store.MutateAsync<(int Status, string? Error, MarketplaceItemEntity? Item)>(db =>
        {
            var item = db.Marketplace.FirstOrDefault(i => i.Id == id);
            if (item is null) return (StatusCodes.Status404NotFound, $"Marketplace item '{id}' not found.", null);
            if (!HttpContext.IsOwnerOrDemo(item.SellerId))
                return (StatusCodes.Status403Forbidden, "Only the seller can change listing status.", null);

            item.Status = nextStatus;
            item.IsSold = nextStatus == "sold";
            return (StatusCodes.Status200OK, null, item.Clone());
        });

        if (outcome.Status != StatusCodes.Status200OK)
            return StatusCode(outcome.Status, new { message = outcome.Error });

        return Ok(outcome.Item);
    }
}
