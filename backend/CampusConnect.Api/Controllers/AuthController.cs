using CampusConnect.Api.Data;
using CampusConnect.Api.Models;
using CampusConnect.Api.Security;
using Microsoft.AspNetCore.Mvc;

namespace CampusConnect.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController : ControllerBase
{
    private static readonly Dictionary<string, string> DepartmentMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Computer Science"] = "School of Computing",
        ["Artificial Intelligence"] = "Data Science Institute",
        ["Software Engineering"] = "School of Computing",
        ["Cybersecurity"] = "School of Computing",
        ["Bioinformatics"] = "Faculty of Sciences"
    };

    private readonly JsonDataStore _store;
    private readonly PasswordHasher _hasher;
    private readonly JwtTokenService _jwt;

    public AuthController(JsonDataStore store, PasswordHasher hasher, JwtTokenService jwt)
    {
        _store = store;
        _hasher = hasher;
        _jwt = jwt;
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        var rawIdentifier = !string.IsNullOrWhiteSpace(request.Identifier) ? request.Identifier : request.Email;
        if (string.IsNullOrWhiteSpace(rawIdentifier) || string.IsNullOrWhiteSpace(request.Password))
        {
            return BadRequest(new AuthResponse
            {
                Success = false,
                Message = "Email or Student ID and password are required."
            });
        }

        var cleanId = rawIdentifier.Trim().ToLowerInvariant();
        var user = await _store.ReadAsync(db =>
            db.Users.FirstOrDefault(u =>
                u.Email.Equals(cleanId, StringComparison.OrdinalIgnoreCase) ||
                u.StudentId.Equals(cleanId, StringComparison.OrdinalIgnoreCase)));

        if (user is null || !_hasher.Verify(request.Password, user.PasswordHash))
        {
            return Unauthorized(new AuthResponse
            {
                Success = false,
                Message = "Invalid email/student ID or password."
            });
        }

        var token = _jwt.CreateToken(user);
        return Ok(new AuthResponse
        {
            Success = true,
            Message = "Login successful.",
            User = UserDto.FromEntity(user),
            Token = token
        });
    }

    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name) ||
            string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrWhiteSpace(request.Password))
        {
            return BadRequest(new AuthResponse
            {
                Success = false,
                Message = "Name, email, and password are required."
            });
        }

        var cleanEmail = request.Email.Trim().ToLowerInvariant();
        var result = await _store.MutateAsync<(bool Conflict, UserEntity? User)>(db =>
        {
            if (db.Users.Any(u => u.Email.Equals(cleanEmail, StringComparison.OrdinalIgnoreCase)))
            {
                return (true, null);
            }

            var major = string.IsNullOrWhiteSpace(request.Major) ? "Computer Science" : request.Major.Trim();
            var department = !string.IsNullOrWhiteSpace(request.Department)
                ? request.Department.Trim()
                : (DepartmentMap.TryGetValue(major, out var mappedDept) ? mappedDept : "School of Computing");

            var newId = !string.IsNullOrWhiteSpace(request.Id) && !db.Users.Any(u => u.Id == request.Id)
                ? request.Id.Trim()
                : $"u_{Guid.NewGuid().ToString("N")[..8]}";

            var entity = new UserEntity
            {
                Id = newId,
                Name = request.Name.Trim(),
                Email = cleanEmail,
                PasswordHash = _hasher.Hash(request.Password),
                Headline = !string.IsNullOrWhiteSpace(request.Headline) ? request.Headline.Trim() : $"{major} Scholar",
                Major = major,
                Department = department,
                Semester = !string.IsNullOrWhiteSpace(request.Semester) ? request.Semester.Trim() : "Fall 2026",
                University = !string.IsNullOrWhiteSpace(request.University) ? request.University.Trim() : "Pacific University",
                Year = !string.IsNullOrWhiteSpace(request.Year) ? request.Year.Trim() : "Freshman",
                Bio = !string.IsNullOrWhiteSpace(request.Bio) ? request.Bio.Trim() : "Student scholar showcasing coursework, projects, and research.",
                Avatar = !string.IsNullOrWhiteSpace(request.Avatar) ? request.Avatar.Trim() : "assets/images/avatar-1.svg",
                CoverImage = !string.IsNullOrWhiteSpace(request.CoverImage) ? request.CoverImage.Trim() : "assets/images/cover-default.svg",
                StudentId = !string.IsNullOrWhiteSpace(request.StudentId) ? request.StudentId.Trim() : $"PU-{DateTime.UtcNow.Year}-{Random.Shared.Next(1000, 9999)}",
                Gpa = !string.IsNullOrWhiteSpace(request.Gpa) ? request.Gpa.Trim() : "3.50",
                Location = !string.IsNullOrWhiteSpace(request.Location) ? request.Location.Trim() : "Campus Science Center",
                Skills = request.Skills is not null ? new List<string>(request.Skills) : new List<string>(),
                Courses = request.Courses is not null ? new List<string>(request.Courses) : new List<string>(),
                Friends = new List<string>(),
                CreatedAt = DateTime.UtcNow.ToString("O")
            };

            db.Users.Add(entity);
            return (false, entity);
        });

        if (result.Conflict || result.User is null)
        {
            return Conflict(new AuthResponse
            {
                Success = false,
                Message = "An account with this email already exists."
            });
        }

        var token = _jwt.CreateToken(result.User);
        return StatusCode(StatusCodes.Status201Created, new AuthResponse
        {
            Success = true,
            Message = "Account registered successfully.",
            User = UserDto.FromEntity(result.User),
            Token = token
        });
    }

    [HttpPost("demo-token")]
    public async Task<IActionResult> DemoToken([FromBody] DemoTokenRequest? request)
    {
        var userId = string.IsNullOrWhiteSpace(request?.UserId) ? "u1" : request.UserId.Trim();
        var user = await _store.ReadAsync(db => db.Users.FirstOrDefault(u => u.Id == userId));
        if (user is null)
        {
            return NotFound(new AuthResponse { Success = false, Message = $"User '{userId}' not found." });
        }

        var token = _jwt.CreateToken(user);
        return Ok(new AuthResponse
        {
            Success = true,
            Message = "Demo session token issued.",
            User = UserDto.FromEntity(user),
            Token = token
        });
    }

    [HttpGet("me")]
    public async Task<IActionResult> Me()
    {
        var authUserId = HttpContext.GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(authUserId))
        {
            return Unauthorized(new { message = "Valid Bearer JWT token is required." });
        }

        var user = await _store.ReadAsync(db => db.Users.FirstOrDefault(u => u.Id == authUserId));
        if (user is null)
        {
            return NotFound(new { message = "Authenticated user not found." });
        }

        return Ok(UserDto.FromEntity(user));
    }
}
