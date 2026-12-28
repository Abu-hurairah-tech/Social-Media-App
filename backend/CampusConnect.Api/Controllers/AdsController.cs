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
            return query.ToList();
        });

        return Ok(ads);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateAdCampaignRequest request)
    {
        var currentUserId = HttpContext.GetCurrentUserId();
        var created = await _store.MutateAsync<AdCampaignEntity>(db =>
        {
            var user = db.Users.FirstOrDefault(u => u.Id == currentUserId);
            var id = !string.IsNullOrWhiteSpace(request.Id) && !db.AdCampaigns.Any(a => a.Id == request.Id)
                ? request.Id.Trim()
                : $"ad_{Guid.NewGuid().ToString("N")[..8]}";

            var budget = Math.Max(10.0, request.BudgetTotal ?? request.Budget ?? 100.0);

            var ad = new AdCampaignEntity
            {
                Id = id,
                Title = !string.IsNullOrWhiteSpace(request.Title) ? request.Title.Trim() : "Campus Showcase Ad",
                SponsorName = !string.IsNullOrWhiteSpace(request.SponsorName) ? request.SponsorName.Trim() : (user?.Name ?? "University Sponsor"),
                Tagline = request.Tagline?.Trim() ?? string.Empty,
                TargetAudience = !string.IsNullOrWhiteSpace(request.TargetAudience) ? request.TargetAudience.Trim() : "All Students",
                Placement = !string.IsNullOrWhiteSpace(request.Placement) ? request.Placement.Trim() : "feed",
                BudgetTotal = Math.Round(budget, 2),
                BudgetSpent = 0.0,
                Clicks = 0,
                Impressions = 0,
                Status = "active",
                CtaText = !string.IsNullOrWhiteSpace(request.CtaText) ? request.CtaText.Trim() : "Learn More",
                CtaLink = !string.IsNullOrWhiteSpace(request.CtaLink) ? request.CtaLink.Trim() : "#",
                Badge = !string.IsNullOrWhiteSpace(request.Badge) ? request.Badge.Trim() : "Sponsored",
                Image = !string.IsNullOrWhiteSpace(request.Image) ? request.Image.Trim() : "assets/images/cover-default.svg",
                CreatedAt = DateTime.UtcNow.ToString("O")
            };

            db.AdCampaigns.Insert(0, ad);
            return ad;
        });

        return StatusCode(StatusCodes.Status201Created, created);
    }

    [HttpPost("{id}/impression")]
    public async Task<IActionResult> RecordImpression(string id)
    {
        var updated = await _store.MutateAsync<AdCampaignEntity?>(db =>
        {
            var ad = db.AdCampaigns.FirstOrDefault(a => a.Id == id);
            if (ad is null) return null;
            ad.Impressions++;
            return ad;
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
            ad.Clicks++;
            ad.BudgetSpent = Math.Min(ad.BudgetTotal > 0 ? ad.BudgetTotal : 100.0, Math.Round(ad.BudgetSpent + 0.35, 2));
            return ad;
        });

        if (updated is null) return NotFound(new { message = $"Ad campaign '{id}' not found." });
        return Ok(updated);
    }
}
