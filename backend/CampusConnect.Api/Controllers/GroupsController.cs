using CampusConnect.Api.Data;
using CampusConnect.Api.Models;
using CampusConnect.Api.Security;
using Microsoft.AspNetCore.Mvc;

namespace CampusConnect.Api.Controllers;

[ApiController]
[Route("api/groups")]
public sealed class GroupsController : ControllerBase
{
    private readonly JsonDataStore _store;

    public GroupsController(JsonDataStore store)
    {
        _store = store;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var groups = await _store.ReadAsync(db => db.Groups.ToList());
        return Ok(groups);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(string id)
    {
        var group = await _store.ReadAsync(db => db.Groups.FirstOrDefault(g => g.Id == id));
        if (group is null) return NotFound(new { message = $"Group '{id}' not found." });
        return Ok(group);
    }

    [HttpGet("{id}/posts")]
    public async Task<IActionResult> GetPosts(string id)
    {
        var posts = await _store.ReadAsync(db =>
            db.Posts.Where(p => p.GroupId == id).OrderByDescending(p => p.CreatedAt).ToList());
        return Ok(posts);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateGroupRequest request)
    {
        var currentUserId = !string.IsNullOrWhiteSpace(request.CreatorId)
            ? request.CreatorId.Trim()
            : HttpContext.GetCurrentUserId();

        var created = await _store.MutateAsync<GroupEntity>(db =>
        {
            var id = !string.IsNullOrWhiteSpace(request.Id) && !db.Groups.Any(g => g.Id == request.Id)
                ? request.Id.Trim()
                : $"g_{Guid.NewGuid().ToString("N")[..8]}";

            var group = new GroupEntity
            {
                Id = id,
                Name = !string.IsNullOrWhiteSpace(request.Name) ? request.Name.Trim() : "New Academic Group",
                Code = !string.IsNullOrWhiteSpace(request.Code) ? request.Code.Trim().ToUpperInvariant() : $"GROUP-{Random.Shared.Next(100, 999)}",
                Category = !string.IsNullOrWhiteSpace(request.Category) ? request.Category.Trim() : "Academic",
                Description = request.Description?.Trim() ?? string.Empty,
                Banner = !string.IsNullOrWhiteSpace(request.Banner) ? request.Banner.Trim() : "assets/images/cover-default.svg",
                Members = new List<string> { currentUserId },
                PostCount = 0,
                CreatorId = currentUserId,
                CreatedAt = DateTime.UtcNow.ToString("O")
            };

            db.Groups.Add(group);
            return group;
        });

        return StatusCode(StatusCodes.Status201Created, created);
    }

    [HttpPost("{id}/membership")]
    public async Task<IActionResult> ToggleMembership(string id)
    {
        var currentUserId = HttpContext.GetCurrentUserId();
        var updated = await _store.MutateAsync<GroupEntity?>(db =>
        {
            var group = db.Groups.FirstOrDefault(g => g.Id == id);
            if (group is null) return null;

            if (group.Members.Contains(currentUserId))
                group.Members.Remove(currentUserId);
            else
                group.Members.Add(currentUserId);

            return group;
        });

        if (updated is null) return NotFound(new { message = $"Group '{id}' not found." });
        return Ok(updated);
    }
}
