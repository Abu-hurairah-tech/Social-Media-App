using CampusConnect.Api.Data;
using CampusConnect.Api.Models;
using CampusConnect.Api.Security;
using Microsoft.AspNetCore.Mvc;

namespace CampusConnect.Api.Controllers;

[ApiController]
[Route("api/opportunities")]
public sealed class OpportunitiesController : ControllerBase
{
    private static readonly HashSet<string> AllowedTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "Research", "Internship", "TA", "Fellowship", "Project"
    };

    private readonly JsonDataStore _store;

    public OpportunitiesController(JsonDataStore store)
    {
        _store = store;
    }

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] string? type = null, [FromQuery] string? q = null)
    {
        var items = await _store.ReadAsync(db =>
        {
            var query = db.Opportunities.AsEnumerable();
            if (!string.IsNullOrWhiteSpace(type) && !string.Equals(type, "all", StringComparison.OrdinalIgnoreCase))
            {
                var cleanType = type.Trim();
                query = query.Where(o => string.Equals(o.Type, cleanType, StringComparison.OrdinalIgnoreCase));
            }
            if (!string.IsNullOrWhiteSpace(q))
            {
                var cleanQ = q.Trim();
                query = query.Where(o =>
                    o.Title.Contains(cleanQ, StringComparison.OrdinalIgnoreCase) ||
                    o.Organization.Contains(cleanQ, StringComparison.OrdinalIgnoreCase) ||
                    o.Description.Contains(cleanQ, StringComparison.OrdinalIgnoreCase) ||
                    o.RequiredSkills.Any(s => s.Contains(cleanQ, StringComparison.OrdinalIgnoreCase)));
            }
            return query.OrderByDescending(o => o.CreatedAt).Select(o => o.Clone()).ToList();
        });

        return Ok(items);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateOpportunityRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Organization))
        {
            return BadRequest(new { message = "Title and organization are required." });
        }

        var actorId = HttpContext.ResolveActorUserId();
        var rawType = InputSanitizer.ClampText(request.Type, 32, "Internship");
        var normalizedType = AllowedTypes.Contains(rawType) ? AllowedTypes.First(t => t.Equals(rawType, StringComparison.OrdinalIgnoreCase)) : "Internship";

        var created = await _store.MutateAsync<OpportunityEntity>(db =>
        {
            var author = db.Users.FirstOrDefault(u => u.Id == actorId);
            var entity = new OpportunityEntity
            {
                Id = $"opp_{Guid.NewGuid().ToString("N")[..8]}",
                Title = InputSanitizer.ClampText(request.Title, 140),
                Organization = InputSanitizer.ClampText(request.Organization, 120),
                Type = normalizedType,
                Location = InputSanitizer.ClampText(request.Location, 120, "Campus / Hybrid"),
                Stipend = InputSanitizer.ClampText(request.Stipend, 80, "Academic Credit"),
                Description = InputSanitizer.ClampText(request.Description, 1200, "Reach out or click Easy Apply to connect with the team."),
                Deadline = InputSanitizer.ClampText(request.Deadline, 32, DateTime.UtcNow.AddDays(30).ToString("yyyy-MM-dd")),
                RequiredSkills = InputSanitizer.SanitizeStringList(request.RequiredSkills, 10),
                PostedById = actorId,
                PostedByName = author?.Name ?? "Campus Member",
                ApplicantIds = new List<string>(),
                CreatedAt = DateTime.UtcNow.ToString("O")
            };

            db.Opportunities.Insert(0, entity);
            return entity.Clone();
        });

        return StatusCode(StatusCodes.Status201Created, created);
    }

    [HttpPost("{id}/apply")]
    public async Task<IActionResult> Apply(string id)
    {
        var actorId = HttpContext.ResolveActorUserId();
        var outcome = await _store.MutateAsync<(string Status, bool Applied, OpportunityEntity? Opportunity)>(db =>
        {
            var opp = db.Opportunities.FirstOrDefault(o => o.Id == id);
            if (opp is null) return ("not_found", false, null);

            opp.ApplicantIds ??= new();
            var actor = db.Users.FirstOrDefault(u => u.Id == actorId);
            var alreadyApplied = opp.ApplicantIds.Contains(actorId, StringComparer.Ordinal);
            if (!alreadyApplied)
            {
                opp.ApplicantIds.Add(actorId);
                JsonDataStore.AddNotificationUnsafe(
                    db,
                    opp.PostedById,
                    actorId,
                    actor?.Name ?? "A student",
                    "opportunity",
                    $"applied to your role: {opp.Title}.",
                    "index.html");
            }

            return ("ok", !alreadyApplied, opp.Clone());
        });

        if (outcome.Status == "not_found") return NotFound(new { message = "Opportunity not found." });
        return Ok(new
        {
            success = true,
            newlyApplied = outcome.Applied,
            opportunity = outcome.Opportunity,
            message = outcome.Applied ? "Application submitted via Easy Apply!" : "You have already applied to this opportunity."
        });
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(string id)
    {
        var actorId = HttpContext.ResolveActorUserId();
        var status = await _store.MutateAsync<string>(db =>
        {
            var opp = db.Opportunities.FirstOrDefault(o => o.Id == id);
            if (opp is null) return "not_found";
            if (!string.Equals(opp.PostedById, actorId, StringComparison.Ordinal)) return "forbidden";
            db.Opportunities.Remove(opp);
            return "ok";
        });

        if (status == "not_found") return NotFound(new { message = "Opportunity not found." });
        if (status == "forbidden") return StatusCode(StatusCodes.Status403Forbidden, new { message = "Only the poster can delete this opportunity." });
        return Ok(new { success = true, id });
    }
}
