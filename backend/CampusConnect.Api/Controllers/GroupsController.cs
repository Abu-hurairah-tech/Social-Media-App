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
        var groups = await _store.ReadAsync(db => db.Groups.Select(g => g.Clone()).ToList());
        return Ok(groups);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(string id)
    {
        var group = await _store.ReadAsync(db => db.Groups.FirstOrDefault(g => g.Id == id)?.Clone());
        if (group is null) return NotFound(new { message = $"Group '{id}' not found." });
        return Ok(group);
    }

    [HttpGet("{id}/posts")]
    public async Task<IActionResult> GetPosts(string id)
    {
        var result = await _store.ReadAsync<(bool Exists, List<PostEntity> Posts)>(db =>
        {
            var exists = db.Groups.Any(g => g.Id == id);
            var posts = db.Posts
                .Where(p => p.GroupId == id)
                .OrderByDescending(p => p.CreatedAt)
                .Select(p => p.Clone())
                .ToList();
            return (exists, posts);
        });

        if (!result.Exists) return NotFound(new { message = $"Group '{id}' not found." });
        return Ok(result.Posts);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateGroupRequest request)
    {
        if (HttpContext.IsSpoofingAttempt(request.CreatorId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Cannot create a group on behalf of another user." });
        }

        var currentUserId = HttpContext.ResolveActorUserId(request.CreatorId);
        var created = await _store.MutateAsync<GroupEntity>(db =>
        {
            var id = !string.IsNullOrWhiteSpace(request.Id) && !db.Groups.Any(g => g.Id == request.Id.Trim())
                ? InputSanitizer.ClampText(request.Id, 64)
                : $"g_{Guid.NewGuid().ToString("N")[..8]}";

            var group = new GroupEntity
            {
                Id = id,
                Name = InputSanitizer.ClampText(request.Name, 120, "New Academic Group"),
                Code = InputSanitizer.ClampText(request.Code, 24, $"GROUP-{Random.Shared.Next(100, 999)}").ToUpperInvariant(),
                Category = InputSanitizer.ClampText(request.Category, 40, "Academic"),
                Description = InputSanitizer.ClampText(request.Description, 1000),
                Banner = InputSanitizer.SanitizeSafeUrlOrPath(request.Banner, "assets/images/cover-default.svg"),
                Members = new List<string> { currentUserId },
                PostCount = 0,
                CreatorId = currentUserId,
                CreatedAt = DateTime.UtcNow.ToString("O")
            };

            db.Groups.Add(group);
            return group.Clone();
        });

        return StatusCode(StatusCodes.Status201Created, created);
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> Update(string id, [FromBody] UpdateGroupRequest request)
    {
        var outcome = await _store.MutateAsync<(int Status, string? Error, GroupEntity? Group)>(db =>
        {
            var group = db.Groups.FirstOrDefault(g => g.Id == id);
            if (group is null) return (StatusCodes.Status404NotFound, $"Group '{id}' not found.", null);
            if (!HttpContext.IsOwnerOrDemo(group.CreatorId))
                return (StatusCodes.Status403Forbidden, "Only the group creator can edit this group.", null);

            if (!string.IsNullOrWhiteSpace(request.Name)) group.Name = InputSanitizer.ClampText(request.Name, 120);
            if (!string.IsNullOrWhiteSpace(request.Code)) group.Code = InputSanitizer.ClampText(request.Code, 24).ToUpperInvariant();
            if (!string.IsNullOrWhiteSpace(request.Category)) group.Category = InputSanitizer.ClampText(request.Category, 40);
            if (request.Description is not null) group.Description = InputSanitizer.ClampText(request.Description, 1000);
            if (request.Banner is not null) group.Banner = InputSanitizer.SanitizeSafeUrlOrPath(request.Banner, group.Banner);

            return (StatusCodes.Status200OK, null, group.Clone());
        });

        if (outcome.Status != StatusCodes.Status200OK)
            return StatusCode(outcome.Status, new { message = outcome.Error });

        return Ok(outcome.Group);
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(string id)
    {
        var outcome = await _store.MutateAsync<(int Status, string? Error)>(db =>
        {
            var group = db.Groups.FirstOrDefault(g => g.Id == id);
            if (group is null) return (StatusCodes.Status404NotFound, $"Group '{id}' not found.");
            if (!HttpContext.IsOwnerOrDemo(group.CreatorId))
                return (StatusCodes.Status403Forbidden, "Only the group creator can delete this group.");

            db.Groups.Remove(group);
            return (StatusCodes.Status200OK, null);
        });

        if (outcome.Status != StatusCodes.Status200OK)
            return StatusCode(outcome.Status, new { message = outcome.Error });

        return Ok(new { deleted = true, groupId = id });
    }

    [HttpPost("{id}/membership")]
    public async Task<IActionResult> ToggleMembership(string id)
    {
        var currentUserId = HttpContext.ResolveActorUserId();
        var updated = await _store.MutateAsync<GroupEntity?>(db =>
        {
            var group = db.Groups.FirstOrDefault(g => g.Id == id);
            if (group is null) return null;

            if (group.Members.Contains(currentUserId))
                group.Members.Remove(currentUserId);
            else
                group.Members.Add(currentUserId);

            return group.Clone();
        });

        if (updated is null) return NotFound(new { message = $"Group '{id}' not found." });
        return Ok(updated);
    }
}
