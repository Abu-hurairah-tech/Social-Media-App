using CampusConnect.Api.Data;
using CampusConnect.Api.Models;
using Microsoft.AspNetCore.Mvc;

namespace CampusConnect.Api.Controllers;

[ApiController]
[Route("api/search")]
public sealed class SearchController : ControllerBase
{
    private readonly JsonDataStore _store;

    public SearchController(JsonDataStore store)
    {
        _store = store;
    }

    [HttpGet]
    public async Task<IActionResult> Search([FromQuery] string? q = null)
    {
        var clean = (q ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(clean))
        {
            return Ok(new
            {
                query = "",
                users = Array.Empty<UserDto>(),
                posts = Array.Empty<PostEntity>(),
                groups = Array.Empty<GroupEntity>(),
                marketplace = Array.Empty<MarketplaceItemEntity>(),
                opportunities = Array.Empty<OpportunityEntity>()
            });
        }

        var result = await _store.ReadAsync(db =>
        {
            var users = db.Users
                .Where(u =>
                    u.Name.Contains(clean, StringComparison.OrdinalIgnoreCase) ||
                    u.Headline.Contains(clean, StringComparison.OrdinalIgnoreCase) ||
                    u.Major.Contains(clean, StringComparison.OrdinalIgnoreCase) ||
                    u.Skills.Any(s => s.Contains(clean, StringComparison.OrdinalIgnoreCase)))
                .Take(6)
                .Select(UserDto.FromEntity)
                .ToList();

            var posts = db.Posts
                .Where(p =>
                    p.Title.Contains(clean, StringComparison.OrdinalIgnoreCase) ||
                    p.Content.Contains(clean, StringComparison.OrdinalIgnoreCase) ||
                    p.CourseCode.Contains(clean, StringComparison.OrdinalIgnoreCase) ||
                    p.Tags.Any(t => t.Contains(clean, StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(p => p.CreatedAt)
                .Take(6)
                .Select(p => p.Clone())
                .ToList();

            var groups = db.Groups
                .Where(g =>
                    g.Name.Contains(clean, StringComparison.OrdinalIgnoreCase) ||
                    g.Code.Contains(clean, StringComparison.OrdinalIgnoreCase) ||
                    g.Category.Contains(clean, StringComparison.OrdinalIgnoreCase) ||
                    g.Description.Contains(clean, StringComparison.OrdinalIgnoreCase))
                .Take(6)
                .Select(g => g.Clone())
                .ToList();

            var marketplace = db.Marketplace
                .Where(m =>
                    m.Title.Contains(clean, StringComparison.OrdinalIgnoreCase) ||
                    m.Category.Contains(clean, StringComparison.OrdinalIgnoreCase) ||
                    m.CourseCode.Contains(clean, StringComparison.OrdinalIgnoreCase) ||
                    m.Description.Contains(clean, StringComparison.OrdinalIgnoreCase))
                .Take(6)
                .Select(m => m.Clone())
                .ToList();

            var opportunities = db.Opportunities
                .Where(o =>
                    o.Title.Contains(clean, StringComparison.OrdinalIgnoreCase) ||
                    o.Organization.Contains(clean, StringComparison.OrdinalIgnoreCase) ||
                    o.Type.Contains(clean, StringComparison.OrdinalIgnoreCase) ||
                    o.RequiredSkills.Any(s => s.Contains(clean, StringComparison.OrdinalIgnoreCase)))
                .Take(6)
                .Select(o => o.Clone())
                .ToList();

            return new
            {
                query = clean,
                users,
                posts,
                groups,
                marketplace,
                opportunities
            };
        });

        return Ok(result);
    }
}
