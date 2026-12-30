using CampusConnect.Api.Data;
using CampusConnect.Api.Models;
using CampusConnect.Api.Security;
using Microsoft.AspNetCore.Mvc;

namespace CampusConnect.Api.Controllers;

[ApiController]
[Route("api/users")]
public sealed class UsersController : ControllerBase
{
    private readonly JsonDataStore _store;

    public UsersController(JsonDataStore store)
    {
        _store = store;
    }

    [HttpGet]
    public async Task<IActionResult> Search([FromQuery] string? q, [FromQuery] string? major)
    {
        var users = await _store.ReadAsync(db =>
        {
            IEnumerable<UserEntity> query = db.Users;

            if (!string.IsNullOrWhiteSpace(major) && !major.Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                var m = major.Trim();
                query = query.Where(u => u.Major.Equals(m, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = q.Trim().ToLowerInvariant();
                query = query.Where(u =>
                    u.Name.ToLowerInvariant().Contains(term) ||
                    u.Email.ToLowerInvariant().Contains(term) ||
                    u.Major.ToLowerInvariant().Contains(term) ||
                    u.Department.ToLowerInvariant().Contains(term) ||
                    u.StudentId.ToLowerInvariant().Contains(term) ||
                    u.Headline.ToLowerInvariant().Contains(term) ||
                    u.Year.ToLowerInvariant().Contains(term) ||
                    u.Location.ToLowerInvariant().Contains(term) ||
                    u.Skills.Any(s => s.ToLowerInvariant().Contains(term)) ||
                    u.Courses.Any(c => c.ToLowerInvariant().Contains(term)));
            }

            return query.Select(UserDto.FromEntity).ToList();
        });

        return Ok(users);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(string id)
    {
        var userDto = await _store.ReadAsync(db =>
        {
            var user = db.Users.FirstOrDefault(u => u.Id == id);
            return user is null ? null : UserDto.FromEntity(user);
        });

        if (userDto is null) return NotFound(new { message = $"User '{id}' not found." });
        return Ok(userDto);
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> Update(string id, [FromBody] UpdateProfileRequest request)
    {
        if (!HttpContext.IsOwnerOrDemo(id))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "You can only update your own profile." });
        }

        var updated = await _store.MutateAsync<UserDto?>(db =>
        {
            var user = db.Users.FirstOrDefault(u => u.Id == id);
            if (user is null) return null;

            if (!string.IsNullOrWhiteSpace(request.Name))
            {
                var newName = InputSanitizer.ClampText(request.Name, 120);
                if (!string.Equals(user.Name, newName, StringComparison.Ordinal))
                {
                    user.Name = newName;
                    foreach (var item in db.Marketplace.Where(i => i.SellerId == id))
                    {
                        item.SellerName = newName;
                    }
                }
            }

            if (request.Headline is not null) user.Headline = InputSanitizer.ClampText(request.Headline, 160);
            if (!string.IsNullOrWhiteSpace(request.Major)) user.Major = InputSanitizer.ClampText(request.Major, 80);
            if (!string.IsNullOrWhiteSpace(request.Department)) user.Department = InputSanitizer.ClampText(request.Department, 100);
            if (!string.IsNullOrWhiteSpace(request.Semester)) user.Semester = InputSanitizer.ClampText(request.Semester, 40);
            if (!string.IsNullOrWhiteSpace(request.University)) user.University = InputSanitizer.ClampText(request.University, 120);
            if (!string.IsNullOrWhiteSpace(request.Year)) user.Year = InputSanitizer.ClampText(request.Year, 40);
            if (request.Bio is not null) user.Bio = InputSanitizer.ClampText(request.Bio, 1500);
            if (request.Avatar is not null) user.Avatar = InputSanitizer.SanitizeSafeUrlOrPath(request.Avatar, user.Avatar);
            if (request.CoverImage is not null) user.CoverImage = InputSanitizer.SanitizeSafeUrlOrPath(request.CoverImage, user.CoverImage);
            if (request.Gpa is not null) user.Gpa = InputSanitizer.SanitizeGpa(request.Gpa, user.Gpa);
            if (request.Location is not null) user.Location = InputSanitizer.ClampText(request.Location, 120);
            if (request.Skills is not null) user.Skills = InputSanitizer.SanitizeStringList(request.Skills);
            if (request.Courses is not null) user.Courses = InputSanitizer.SanitizeStringList(request.Courses);
            if (request.OpenToOpportunities.HasValue) user.OpenToOpportunities = request.OpenToOpportunities.Value;

            return UserDto.FromEntity(user);
        });

        if (updated is null) return NotFound(new { message = $"User '{id}' not found." });
        return Ok(updated);
    }

    [HttpPost("{id}/skills/endorse")]
    public async Task<IActionResult> EndorseSkill(string id, [FromBody] EndorseSkillRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Skill))
        {
            return BadRequest(new { message = "Skill name is required." });
        }

        var actorId = HttpContext.ResolveActorUserId();
        if (string.Equals(actorId, id, StringComparison.Ordinal))
        {
            return BadRequest(new { message = "You cannot endorse your own skill." });
        }

        var cleanSkill = InputSanitizer.ClampText(request.Skill, 80);

        var outcome = await _store.MutateAsync<(string Status, bool Endorsed, UserDto? User)>(db =>
        {
            var target = db.Users.FirstOrDefault(u => u.Id == id);
            if (target is null) return ("not_found", false, null);

            target.SkillEndorsements ??= new();
            var matchedKey = target.SkillEndorsements.Keys.FirstOrDefault(k => string.Equals(k, cleanSkill, StringComparison.OrdinalIgnoreCase)) ?? cleanSkill;
            if (!target.SkillEndorsements.TryGetValue(matchedKey, out var endorsers) || endorsers is null)
            {
                endorsers = new List<string>();
                target.SkillEndorsements[matchedKey] = endorsers;
            }

            bool endorsed;
            if (endorsers.Contains(actorId, StringComparer.Ordinal))
            {
                endorsers.Remove(actorId);
                endorsed = false;
            }
            else
            {
                endorsers.Add(actorId);
                endorsed = true;
                var actor = db.Users.FirstOrDefault(u => u.Id == actorId);
                JsonDataStore.AddNotificationUnsafe(
                    db,
                    target.Id,
                    actorId,
                    actor?.Name ?? "A peer",
                    "endorsement",
                    $"endorsed your skill {matchedKey}.",
                    "pages/profile.html");
            }

            return ("ok", endorsed, UserDto.FromEntity(target));
        });

        if (outcome.Status == "not_found") return NotFound(new { message = $"User '{id}' not found." });
        return Ok(new
        {
            success = true,
            skill = cleanSkill,
            endorsed = outcome.Endorsed,
            user = outcome.User
        });
    }
}
