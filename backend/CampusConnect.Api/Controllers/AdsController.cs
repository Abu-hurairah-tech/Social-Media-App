using CampusConnect.Api.Data;
using CampusConnect.Api.Models;
using CampusConnect.Api.Security;
using Microsoft.AspNetCore.Mvc;

namespace CampusConnect.Api.Controllers;

[ApiController]
[Route("api/ads")]
public sealed class AdsController : ControllerBase
{
    private readonly JsonDataStore _store;

    public AdsController(JsonDataStore store)
    {
        _store = store;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] bool? activeOnly, [FromQuery] string? placement)
    {
        var ads = await _store.ReadAsync(db =>
        {
            IEnumerable<AdCampaignEntity> query = db.AdCampaigns;
            if (activeOnly == true)
            {
                query = query.Where(a => string.Equals(a.Status, "active", StringComparison.OrdinalIgnoreCase));
            }
            if (!string.IsNullOrWhiteSpace(placement))
            {
                var p = placement.Trim().ToLowerInvariant();
                query = query.Where(a =>
                {
                    var ap = string.IsNullOrWhiteSpace(a.Placement) ? "feed" : a.Placement.ToLowerInvariant();
                    return ap == p || ap == "all";
                });
            }
            return query.Select(a => a.Clone()).ToList();
        });

        return Ok(ads);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(string id)
    {
        var ad = await _store.ReadAsync(db => db.AdCampaigns.FirstOrDefault(a => a.Id == id)?.Clone());
        if (ad is null) return NotFound(new { message = $"Ad campaign '{id}' not found." });
        return Ok(ad);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateAdCampaignRequest request)
    {
        var rawBudget = request.BudgetTotal ?? request.Budget;
        if (rawBudget.HasValue && !double.IsFinite(rawBudget.Value))
        {
            return BadRequest(new { message = "Budget must be a finite number." });
        }

        var safeBudget = InputSanitizer.SanitizeFiniteMoney(rawBudget, min: 10.0, max: 1_000_000.0, fallback: 100.0);
        var currentUserId = HttpContext.ResolveActorUserId();

        var created = await _store.MutateAsync<AdCampaignEntity>(db =>
        {
            var user = db.Users.FirstOrDefault(u => u.Id == currentUserId);
            var id = !string.IsNullOrWhiteSpace(request.Id) && !db.AdCampaigns.Any(a => a.Id == request.Id.Trim())
                ? InputSanitizer.ClampText(request.Id, 64)
                : $"ad_{Guid.NewGuid().ToString("N")[..8]}";

            var ad = new AdCampaignEntity
            {
                Id = id,
                Title = InputSanitizer.ClampText(request.Title, 160, "Campus Showcase Ad"),
                SponsorName = InputSanitizer.ClampText(request.SponsorName, 120, user?.Name ?? "University Sponsor"),
                Tagline = InputSanitizer.ClampText(request.Tagline, 500),
                TargetAudience = InputSanitizer.ClampText(request.TargetAudience, 80, "All Students"),
                Placement = InputSanitizer.ClampText(request.Placement, 32, "feed"),
                BudgetTotal = safeBudget,
                BudgetSpent = 0.0,
                Clicks = 0,
                Impressions = 0,
                Status = "active",
                CtaText = InputSanitizer.ClampText(request.CtaText, 40, "Learn More"),
                CtaLink = InputSanitizer.SanitizeSafeUrlOrPath(request.CtaLink, "#"),
                Badge = InputSanitizer.ClampText(request.Badge, 40, "Sponsored"),
                Image = InputSanitizer.SanitizeSafeUrlOrPath(request.Image, "assets/images/cover-default.svg"),
                CreatedAt = DateTime.UtcNow.ToString("O")
            };

            db.AdCampaigns.Insert(0, ad);
            return ad.Clone();
        });

        return StatusCode(StatusCodes.Status201Created, created);
    }

    [HttpPatch("{id}/status")]
    public async Task<IActionResult> UpdateStatus(string id, [FromBody] UpdateAdStatusRequest request)
    {
        var nextStatus = request.Status?.Trim().ToLowerInvariant();
        if (nextStatus != "active" && nextStatus != "paused")
        {
            return BadRequest(new { message = "Status must be 'active' or 'paused'." });
        }

        var updated = await _store.MutateAsync<AdCampaignEntity?>(db =>
        {
            var ad = db.AdCampaigns.FirstOrDefault(a => a.Id == id);
            if (ad is null) return null;
            ad.Status = nextStatus;
            return ad.Clone();
        });

        if (updated is null) return NotFound(new { message = $"Ad campaign '{id}' not found." });
        return Ok(updated);
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(string id)
    {
        var deleted = await _store.MutateAsync<bool>(db =>
        {
            var ad = db.AdCampaigns.FirstOrDefault(a => a.Id == id);
            if (ad is null) return false;
            db.AdCampaigns.Remove(ad);
            return true;
        });

        if (!deleted) return NotFound(new { message = $"Ad campaign '{id}' not found." });
        return Ok(new { deleted = true, adId = id });
    }

    [HttpPost("{id}/impression")]
    public async Task<IActionResult> RecordImpression(string id)
    {
        var updated = await _store.MutateAsync<AdCampaignEntity?>(db =>
        {
            var ad = db.AdCampaigns.FirstOrDefault(a => a.Id == id);
            if (ad is null) return null;
            if (string.Equals(ad.Status, "active", StringComparison.OrdinalIgnoreCase))
            {
                ad.Impressions++;
            }
            return ad.Clone();
        });

        if (updated is null) return NotFound(new { message = $"Ad campaign '{id}' not found." });
        return Ok(updated);
    }

    [HttpPost("{id}/click")]
    public async Task<IActionResult> RecordClick(string id)
    {
        var updated = await _store.MutateAsync<AdCampaignEntity?>(db =>
        {
            var ad = db.AdCampaigns.FirstOrDefault(a => a.Id == id);
            if (ad is null) return null;
            if (string.Equals(ad.Status, "active", StringComparison.OrdinalIgnoreCase))
            {
                ad.Clicks++;
                var cap = ad.BudgetTotal > 0 ? ad.BudgetTotal : 100.0;
                ad.BudgetSpent = Math.Min(cap, Math.Round(ad.BudgetSpent + 0.35, 2));
            }
            return ad.Clone();
        });

        if (updated is null) return NotFound(new { message = $"Ad campaign '{id}' not found." });
        return Ok(updated);
    }
}
