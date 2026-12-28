using CampusConnect.Api.Data;
using CampusConnect.Api.Models;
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
        var user = await _store.ReadAsync(db => db.Users.FirstOrDefault(u => u.Id == id));
        if (user is null) return NotFound(new { message = $"User '{id}' not found." });
        return Ok(UserDto.FromEntity(user));
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> Update(string id, [FromBody] UpdateProfileRequest request)
    {
        var updated = await _store.MutateAsync<UserEntity?>(db =>
        {
            var user = db.Users.FirstOrDefault(u => u.Id == id);
            if (user is null) return null;

            if (request.Name is not null) user.Name = request.Name.Trim();
            if (request.Headline is not null) user.Headline = request.Headline.Trim();
            if (request.Major is not null) user.Major = request.Major.Trim();
            if (request.Department is not null) user.Department = request.Department.Trim();
            if (request.Semester is not null) user.Semester = request.Semester.Trim();
            if (request.University is not null) user.University = request.University.Trim();
            if (request.Year is not null) user.Year = request.Year.Trim();
            if (request.Bio is not null) user.Bio = request.Bio.Trim();
            if (request.Avatar is not null) user.Avatar = request.Avatar.Trim();
            if (request.CoverImage is not null) user.CoverImage = request.CoverImage.Trim();
            if (request.Gpa is not null) user.Gpa = request.Gpa.Trim();
            if (request.Location is not null) user.Location = request.Location.Trim();
            if (request.Skills is not null) user.Skills = new List<string>(request.Skills);
            if (request.Courses is not null) user.Courses = new List<string>(request.Courses);

            return user;
        });

        if (updated is null) return NotFound(new { message = $"User '{id}' not found." });
        return Ok(UserDto.FromEntity(updated));
    }
}
