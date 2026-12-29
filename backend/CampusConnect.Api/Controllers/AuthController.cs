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

        var cleanName = InputSanitizer.ClampText(request.Name, 120);
        if (cleanName.Length < 2)
        {
            return BadRequest(new AuthResponse
            {
                Success = false,
                Message = "Name must be at least 2 characters."
            });
        }

        if (!InputSanitizer.IsValidEmail(request.Email))
        {
            return BadRequest(new AuthResponse
            {
                Success = false,
                Message = "Please provide a valid university email address."
            });
        }

        if (request.Password.Length < 6 || request.Password.Length > 128)
        {
            return BadRequest(new AuthResponse
            {
                Success = false,
                Message = "Password must be between 6 and 128 characters."
            });
        }

        var cleanEmail = request.Email.Trim().ToLowerInvariant();
        var requestedStudentId = InputSanitizer.ClampText(request.StudentId, 32);

        var result = await _store.MutateAsync<(string? ConflictMessage, UserEntity? User)>(db =>
        {
            if (db.Users.Any(u => u.Email.Equals(cleanEmail, StringComparison.OrdinalIgnoreCase)))
            {
                return ("An account with this email already exists.", null);
            }

            if (!string.IsNullOrWhiteSpace(requestedStudentId) &&
                db.Users.Any(u => u.StudentId.Equals(requestedStudentId, StringComparison.OrdinalIgnoreCase)))
            {
                return ("An account with this Student ID already exists.", null);
            }

            var major = InputSanitizer.ClampText(request.Major, 80, "Computer Science");
            var department = !string.IsNullOrWhiteSpace(request.Department)
                ? InputSanitizer.ClampText(request.Department, 100)
                : (DepartmentMap.TryGetValue(major, out var mappedDept) ? mappedDept : "School of Computing");

            var newId = !string.IsNullOrWhiteSpace(request.Id) && !db.Users.Any(u => u.Id == request.Id.Trim())
                ? InputSanitizer.ClampText(request.Id, 64)
                : $"u_{Guid.NewGuid().ToString("N")[..8]}";

            var entity = new UserEntity
            {
                Id = newId,
                Name = cleanName,
                Email = cleanEmail,
                PasswordHash = _hasher.Hash(request.Password),
                Headline = InputSanitizer.ClampText(request.Headline, 160, $"{major} Scholar"),
                Major = major,
                Department = department,
                Semester = InputSanitizer.ClampText(request.Semester, 40, "Fall 2026"),
                University = InputSanitizer.ClampText(request.University, 120, "Pacific University"),
                Year = InputSanitizer.ClampText(request.Year, 40, "Freshman"),
                Bio = InputSanitizer.ClampText(request.Bio, 1000, "Student scholar showcasing coursework, projects, and research."),
                Avatar = InputSanitizer.SanitizeSafeUrlOrPath(request.Avatar, "assets/images/avatar-1.svg"),
                CoverImage = InputSanitizer.SanitizeSafeUrlOrPath(request.CoverImage, "assets/images/cover-default.svg"),
                StudentId = !string.IsNullOrWhiteSpace(requestedStudentId)
                    ? requestedStudentId
                    : $"PU-{DateTime.UtcNow.Year}-{Random.Shared.Next(1000, 9999)}",
                Gpa = InputSanitizer.SanitizeGpa(request.Gpa, "3.50"),
                Location = InputSanitizer.ClampText(request.Location, 120, "Campus Science Center"),
                Skills = InputSanitizer.SanitizeStringList(request.Skills),
                Courses = InputSanitizer.SanitizeStringList(request.Courses),
                Friends = new List<string>(),
                CreatedAt = DateTime.UtcNow.ToString("O")
            };

            db.Users.Add(entity);
            return (null, entity);
        });

        if (result.ConflictMessage is not null || result.User is null)
        {
            return Conflict(new AuthResponse
            {
                Success = false,
                Message = result.ConflictMessage ?? "Account already exists."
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
        if (!HttpContext.IsDemoSessionAllowed())
        {
            return StatusCode(StatusCodes.Status403Forbidden, new AuthResponse
            {
                Success = false,
                Message = "Demo token issuance is disabled."
            });
        }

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

    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request)
    {
        var authUserId = HttpContext.GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(authUserId))
        {
            return Unauthorized(new { success = false, message = "Valid Bearer JWT token is required." });
        }

        if (string.IsNullOrEmpty(request.CurrentPassword) || string.IsNullOrEmpty(request.NewPassword))
        {
            return BadRequest(new { success = false, message = "Current and new passwords are required." });
        }

        if (request.NewPassword.Length < 6 || request.NewPassword.Length > 128)
        {
            return BadRequest(new { success = false, message = "New password must be between 6 and 128 characters." });
        }

        var outcome = await _store.MutateAsync<string>(db =>
        {
            var user = db.Users.FirstOrDefault(u => u.Id == authUserId);
            if (user is null) return "not_found";
            if (!_hasher.Verify(request.CurrentPassword, user.PasswordHash)) return "wrong_password";

            user.PasswordHash = _hasher.Hash(request.NewPassword);
            return "ok";
        });

        if (outcome == "not_found")
            return NotFound(new { success = false, message = "User not found." });
        if (outcome == "wrong_password")
            return Unauthorized(new { success = false, message = "Current password is incorrect." });

        return Ok(new { success = true, message = "Password updated successfully." });
    }
}
