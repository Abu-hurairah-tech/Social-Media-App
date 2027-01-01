using System.Security.Cryptography;
using System.Text;
using CampusConnect.Api.Data;
using CampusConnect.Api.Models;
using CampusConnect.Api.Security;
using CampusConnect.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace CampusConnect.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController : ControllerBase
{
    private const int MaxFailedAttempts = 5;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromDays(30);
    private static readonly HashSet<string> SeededDemoUserIds = new(StringComparer.Ordinal)
    {
        "u1", "u2", "u3", "u4", "u5"
    };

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
    private readonly IHostEnvironment _env;
    private readonly EmailService _email;

    public AuthController(JsonDataStore store, PasswordHasher hasher, JwtTokenService jwt, IHostEnvironment env, EmailService email)
    {
        _store = store;
        _hasher = hasher;
        _jwt = jwt;
        _env = env;
        _email = email;
    }

    private static string HashOtp(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value.Trim().ToUpperInvariant()))).ToLowerInvariant();

    private static bool VerifyOtpHash(string? storedHash, string? provided)
    {
        if (string.IsNullOrWhiteSpace(storedHash) || string.IsNullOrWhiteSpace(provided)) return false;
        var expected = Encoding.ASCII.GetBytes(storedHash);
        var actual = Encoding.ASCII.GetBytes(HashOtp(provided));
        return expected.Length == actual.Length && CryptographicOperations.FixedTimeEquals(expected, actual);
    }

    private string ClientIp => HttpContext.ResolveClientIp();
    private string ClientUa => InputSanitizer.ClampText(Request.Headers.UserAgent.FirstOrDefault(), 180, "Web Client");

    private static (UserSessionEntity Session, string RawRefreshToken) CreateSessionEntity(string userId, string ip, string ua)
    {
        var rawRefresh = JwtTokenService.GenerateRefreshToken();
        var now = DateTime.UtcNow;
        var session = new UserSessionEntity
        {
            Id = $"sess_{Guid.NewGuid().ToString("N")[..10]}",
            UserId = userId,
            RefreshTokenHash = JwtTokenService.HashRefreshToken(rawRefresh),
            IpAddress = ip,
            UserAgent = ua,
            IsRevoked = false,
            CreatedAt = now.ToString("O"),
            LastUsedAt = now.ToString("O"),
            ExpiresAt = now.Add(SessionLifetime).ToString("O")
        };
        return (session, rawRefresh);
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
        var ip = ClientIp;
        var ua = ClientUa;

        var outcome = await _store.MutateAsync<(string Status, string Message, UserDto? User, string? Token, string? Refresh, string? SessionId)>(db =>
        {
            var user = db.Users.FirstOrDefault(u =>
                u.Email.Equals(cleanId, StringComparison.OrdinalIgnoreCase) ||
                u.StudentId.Equals(cleanId, StringComparison.OrdinalIgnoreCase));

            if (user is null)
            {
                return ("invalid", "Invalid email/student ID or password.", null, null, null, null);
            }

            if (!string.IsNullOrWhiteSpace(user.LockoutEndUtc) &&
                DateTimeOffset.TryParse(user.LockoutEndUtc, out var lockoutEnd) &&
                lockoutEnd > DateTimeOffset.UtcNow)
            {
                var remainingMin = Math.Max(1, (int)Math.Ceiling((lockoutEnd - DateTimeOffset.UtcNow).TotalMinutes));
                JsonDataStore.AddAuditLogUnsafe(db, user.Id, "login_blocked_lockout", "Login blocked while account is locked.", ip, ua);
                return ("locked", $"Account temporarily locked due to too many failed attempts. Try again in {remainingMin} min.", null, null, null, null);
            }

            if (!_hasher.Verify(request.Password, user.PasswordHash))
            {
                user.FailedLoginAttempts++;
                if (user.FailedLoginAttempts >= MaxFailedAttempts)
                {
                    user.LockoutEndUtc = DateTimeOffset.UtcNow.Add(LockoutDuration).ToString("O");
                    JsonDataStore.AddAuditLogUnsafe(db, user.Id, "account_locked", $"Account locked for 5 minutes after {user.FailedLoginAttempts} failed logins.", ip, ua);
                    return ("locked", "Too many failed login attempts. Account locked for 5 minutes.", null, null, null, null);
                }
                JsonDataStore.AddAuditLogUnsafe(db, user.Id, "login_failed", $"Failed password attempt ({user.FailedLoginAttempts}/{MaxFailedAttempts}).", ip, ua);
                return ("invalid", "Invalid email/student ID or password.", null, null, null, null);
            }

            // Password verified — check 2FA if enabled
            if (user.TwoFactorEnabled && !string.IsNullOrWhiteSpace(user.TwoFactorSecret))
            {
                if (string.IsNullOrWhiteSpace(request.TwoFactorCode))
                {
                    return ("2fa_required", "Two-factor authentication code required.", null, null, null, null);
                }

                var codeInput = request.TwoFactorCode.Trim();
                var totpValid = TotpService.VerifyCode(user.TwoFactorSecret, codeInput, 1);
                var usedRecovery = false;

                if (!totpValid && user.RecoveryCodes is { Count: > 0 })
                {
                    var normalized = codeInput.ToUpperInvariant();
                    var idx = user.RecoveryCodes.FindIndex(c => string.Equals(c, normalized, StringComparison.OrdinalIgnoreCase));
                    if (idx >= 0)
                    {
                        user.RecoveryCodes.RemoveAt(idx);
                        usedRecovery = true;
                        totpValid = true;
                    }
                }

                if (!totpValid)
                {
                    user.FailedLoginAttempts++;
                    if (user.FailedLoginAttempts >= MaxFailedAttempts)
                    {
                        user.LockoutEndUtc = DateTimeOffset.UtcNow.Add(LockoutDuration).ToString("O");
                        JsonDataStore.AddAuditLogUnsafe(db, user.Id, "account_locked", "Account locked after repeated invalid 2FA attempts.", ip, ua);
                        return ("locked", "Too many invalid verification attempts. Account locked for 5 minutes.", null, null, null, null);
                    }
                    JsonDataStore.AddAuditLogUnsafe(db, user.Id, "2fa_failed", "Invalid TOTP or recovery code submitted.", ip, ua);
                    return ("invalid_2fa", "Invalid two-factor authentication or recovery code.", null, null, null, null);
                }

                if (usedRecovery)
                {
                    JsonDataStore.AddAuditLogUnsafe(db, user.Id, "recovery_code_used", $"Signed in using single-use recovery code ({user.RecoveryCodes.Count} remaining).", ip, ua);
                }
            }

            user.FailedLoginAttempts = 0;
            user.LockoutEndUtc = null;

            var (session, rawRefresh) = CreateSessionEntity(user.Id, ip, ua);
            db.Sessions.Add(session);
            JsonDataStore.AddAuditLogUnsafe(db, user.Id, "login_success", $"Signed in ({(user.TwoFactorEnabled ? "MFA verified" : "password")}).", ip, ua);

            var token = _jwt.CreateToken(user, session.Id);
            return ("ok", "Login successful.", UserDto.FromEntity(user), token, rawRefresh, session.Id);
        });

        return outcome.Status switch
        {
            "ok" => Ok(new AuthResponse
            {
                Success = true,
                Message = outcome.Message,
                User = outcome.User,
                Token = outcome.Token,
                RefreshToken = outcome.Refresh,
                SessionId = outcome.SessionId
            }),
            "2fa_required" => StatusCode(StatusCodes.Status202Accepted, new AuthResponse
            {
                Success = false,
                RequiresTwoFactor = true,
                Message = outcome.Message
            }),
            "locked" => StatusCode(StatusCodes.Status423Locked, new AuthResponse
            {
                Success = false,
                Message = outcome.Message
            }),
            _ => Unauthorized(new AuthResponse
            {
                Success = false,
                Message = outcome.Message
            })
        };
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
            return BadRequest(new AuthResponse { Success = false, Message = "Name must be at least 2 characters." });
        }

        if (!InputSanitizer.IsValidEmail(request.Email))
        {
            return BadRequest(new AuthResponse { Success = false, Message = "Please provide a valid university email address." });
        }

        if (request.Password.Length < 6 || request.Password.Length > 128)
        {
            return BadRequest(new AuthResponse { Success = false, Message = "Password must be between 6 and 128 characters." });
        }

        var cleanEmail = request.Email.Trim().ToLowerInvariant();
        var requestedStudentId = InputSanitizer.ClampText(request.StudentId, 32);
        var ip = ClientIp;
        var ua = ClientUa;

        var result = await _store.MutateAsync<(string? ConflictMessage, UserEntity? User, string? SessionId, string? RefreshToken)>(db =>
        {
            if (db.Users.Any(u => u.Email.Equals(cleanEmail, StringComparison.OrdinalIgnoreCase)))
                return ("An account with this email already exists.", null, null, null);

            if (!string.IsNullOrWhiteSpace(requestedStudentId) &&
                db.Users.Any(u => u.StudentId.Equals(requestedStudentId, StringComparison.OrdinalIgnoreCase)))
                return ("An account with this Student ID already exists.", null, null, null);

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
                University = InputSanitizer.ClampText(request.University, 120, "Punjab University"),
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
                SavedPostIds = new List<string>(),
                SkillEndorsements = new Dictionary<string, List<string>>(),
                OpenToOpportunities = true,
                CreatedAt = DateTime.UtcNow.ToString("O")
            };

            db.Users.Add(entity);
            var (session, rawRefresh) = CreateSessionEntity(entity.Id, ip, ua);
            db.Sessions.Add(session);
            JsonDataStore.AddAuditLogUnsafe(db, entity.Id, "account_registered", "New student account registered.", ip, ua);
            return (null, entity, session.Id, rawRefresh);
        });

        if (result.ConflictMessage is not null || result.User is null)
        {
            return Conflict(new AuthResponse
            {
                Success = false,
                Message = result.ConflictMessage ?? "Account already exists."
            });
        }

        var token = _jwt.CreateToken(result.User, result.SessionId);
        return StatusCode(StatusCodes.Status201Created, new AuthResponse
        {
            Success = true,
            Message = "Account registered successfully.",
            User = UserDto.FromEntity(result.User),
            Token = token,
            RefreshToken = result.RefreshToken,
            SessionId = result.SessionId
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
        if (_env.IsProduction() && !SeededDemoUserIds.Contains(userId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new AuthResponse
            {
                Success = false,
                Message = "Demo token issuance is restricted to seeded demo profiles in production."
            });
        }

        var ip = ClientIp;
        var ua = ClientUa;

        var result = await _store.MutateAsync<(UserEntity? User, string? SessionId, string? RefreshToken)>(db =>
        {
            var user = db.Users.FirstOrDefault(u => u.Id == userId);
            if (user is null) return (null, null, null);
            var (session, rawRefresh) = CreateSessionEntity(user.Id, ip, ua);
            db.Sessions.Add(session);
            JsonDataStore.AddAuditLogUnsafe(db, user.Id, "demo_session_started", "Issued demo session token.", ip, ua);
            return (user, session.Id, rawRefresh);
        });

        if (result.User is null)
        {
            return NotFound(new AuthResponse { Success = false, Message = $"User '{userId}' not found." });
        }

        var token = _jwt.CreateToken(result.User, result.SessionId);
        return Ok(new AuthResponse
        {
            Success = true,
            Message = "Demo session token issued.",
            User = UserDto.FromEntity(result.User),
            Token = token,
            RefreshToken = result.RefreshToken,
            SessionId = result.SessionId
        });
    }

    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh([FromBody] RefreshTokenRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            return BadRequest(new AuthResponse { Success = false, Message = "Refresh token is required." });
        }

        var providedHash = JwtTokenService.HashRefreshToken(request.RefreshToken.Trim());
        var ip = ClientIp;
        var ua = ClientUa;

        var outcome = await _store.MutateAsync<(string Status, UserDto? User, string? Token, string? Refresh, string? SessionId)>(db =>
        {
            var session = db.Sessions.FirstOrDefault(s =>
                string.Equals(s.RefreshTokenHash, providedHash, StringComparison.Ordinal));

            if (session is null || session.IsRevoked)
                return ("invalid", null, null, null, null);

            if (DateTimeOffset.TryParse(session.ExpiresAt, out var exp) && exp <= DateTimeOffset.UtcNow)
            {
                session.IsRevoked = true;
                return ("expired", null, null, null, null);
            }

            var user = db.Users.FirstOrDefault(u => u.Id == session.UserId);
            if (user is null)
            {
                session.IsRevoked = true;
                return ("invalid", null, null, null, null);
            }

            // Rotate refresh token
            var newRefresh = JwtTokenService.GenerateRefreshToken();
            session.RefreshTokenHash = JwtTokenService.HashRefreshToken(newRefresh);
            session.LastUsedAt = DateTime.UtcNow.ToString("O");
            session.IpAddress = ip;
            session.UserAgent = ua;
            session.ExpiresAt = DateTime.UtcNow.Add(SessionLifetime).ToString("O");

            var newJwt = _jwt.CreateToken(user, session.Id);
            JsonDataStore.AddAuditLogUnsafe(db, user.Id, "token_refreshed", $"Rotated refresh token for session {session.Id}.", ip, ua);
            return ("ok", UserDto.FromEntity(user), newJwt, newRefresh, session.Id);
        });

        if (outcome.Status != "ok")
        {
            return Unauthorized(new AuthResponse
            {
                Success = false,
                Message = outcome.Status == "expired" ? "Session expired. Please sign in again." : "Invalid or revoked refresh token."
            });
        }

        return Ok(new AuthResponse
        {
            Success = true,
            Message = "Token refreshed.",
            User = outcome.User,
            Token = outcome.Token,
            RefreshToken = outcome.Refresh,
            SessionId = outcome.SessionId
        });
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout([FromBody] LogoutRequest? request)
    {
        var currentSid = HttpContext.GetCurrentSessionId();
        var authUserId = HttpContext.GetAuthenticatedUserId();
        var targetSid = !string.IsNullOrWhiteSpace(request?.SessionId) ? request.SessionId.Trim() : currentSid;
        var refreshHash = !string.IsNullOrWhiteSpace(request?.RefreshToken)
            ? JwtTokenService.HashRefreshToken(request.RefreshToken.Trim())
            : null;

        var ip = ClientIp;
        var ua = ClientUa;

        var revoked = await _store.MutateAsync<bool>(db =>
        {
            UserSessionEntity? session = null;
            if (!string.IsNullOrWhiteSpace(targetSid))
            {
                session = db.Sessions.FirstOrDefault(s => s.Id == targetSid);
            }
            if (session is null && !string.IsNullOrWhiteSpace(refreshHash))
            {
                session = db.Sessions.FirstOrDefault(s => s.RefreshTokenHash == refreshHash);
            }

            if (session is null) return false;
            if (!string.IsNullOrWhiteSpace(authUserId) && !string.Equals(session.UserId, authUserId, StringComparison.Ordinal))
                return false;

            session.IsRevoked = true;
            JsonDataStore.AddAuditLogUnsafe(db, session.UserId, "logout", $"Revoked session {session.Id}.", ip, ua);
            return true;
        });

        return Ok(new { success = true, revoked, message = "Signed out and session revoked." });
    }

    [HttpPost("logout-all")]
    public async Task<IActionResult> LogoutAll()
    {
        var authUserId = HttpContext.GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(authUserId))
            return Unauthorized(new { success = false, message = "Valid Bearer JWT token is required." });

        var ip = ClientIp;
        var ua = ClientUa;

        var count = await _store.MutateAsync<int>(db =>
        {
            var revoked = 0;
            foreach (var s in db.Sessions.Where(s => s.UserId == authUserId && !s.IsRevoked))
            {
                s.IsRevoked = true;
                revoked++;
            }
            JsonDataStore.AddAuditLogUnsafe(db, authUserId, "logout_all", $"Revoked {revoked} active session(s).", ip, ua);
            return revoked;
        });

        return Ok(new { success = true, revokedCount = count, message = $"Signed out of {count} session(s)." });
    }

    [HttpGet("sessions")]
    public async Task<IActionResult> GetSessions()
    {
        var authUserId = HttpContext.GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(authUserId))
            return Unauthorized(new { message = "Valid Bearer JWT token is required." });

        var currentSid = HttpContext.GetCurrentSessionId();
        var now = DateTimeOffset.UtcNow;

        var sessions = await _store.ReadAsync(db =>
            db.Sessions
                .Where(s => s.UserId == authUserId && !s.IsRevoked && (!DateTimeOffset.TryParse(s.ExpiresAt, out var exp) || exp > now))
                .OrderByDescending(s => s.LastUsedAt)
                .Select(s => UserSessionDto.FromEntity(s, currentSid))
                .ToList());

        return Ok(sessions);
    }

    [HttpDelete("sessions/{sessionId}")]
    public async Task<IActionResult> RevokeSession(string sessionId)
    {
        var authUserId = HttpContext.GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(authUserId))
            return Unauthorized(new { message = "Valid Bearer JWT token is required." });

        var ip = ClientIp;
        var ua = ClientUa;

        var status = await _store.MutateAsync<string>(db =>
        {
            var session = db.Sessions.FirstOrDefault(s => s.Id == sessionId);
            if (session is null) return "not_found";
            if (!string.Equals(session.UserId, authUserId, StringComparison.Ordinal)) return "forbidden";

            session.IsRevoked = true;
            JsonDataStore.AddAuditLogUnsafe(db, authUserId, "session_revoked", $"Manually revoked session {session.Id}.", ip, ua);
            return "ok";
        });

        if (status == "not_found") return NotFound(new { message = "Session not found." });
        if (status == "forbidden") return StatusCode(StatusCodes.Status403Forbidden, new { message = "You can only revoke your own sessions." });
        return Ok(new { success = true, message = "Session revoked immediately." });
    }

    [HttpGet("audit-log")]
    public async Task<IActionResult> GetAuditLog()
    {
        var authUserId = HttpContext.GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(authUserId))
            return Unauthorized(new { message = "Valid Bearer JWT token is required." });

        var logs = await _store.ReadAsync(db =>
            db.SecurityAuditLogs
                .Where(l => l.UserId == authUserId)
                .OrderByDescending(l => l.CreatedAt)
                .Take(40)
                .Select(l => l.Clone())
                .ToList());

        return Ok(logs);
    }

    [HttpPost("2fa/setup")]
    public async Task<IActionResult> SetupTwoFactor()
    {
        var authUserId = HttpContext.GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(authUserId))
            return Unauthorized(new { message = "Valid Bearer JWT token is required." });

        var ip = ClientIp;
        var ua = ClientUa;

        var result = await _store.MutateAsync<(UserEntity? User, string? Secret)>(db =>
        {
            var user = db.Users.FirstOrDefault(u => u.Id == authUserId);
            if (user is null) return (null, null);

            var secret = TotpService.GenerateSecret();
            user.PendingTwoFactorSecret = secret;
            JsonDataStore.AddAuditLogUnsafe(db, authUserId, "2fa_setup_initiated", "Generated pending TOTP secret for 2FA enrollment.", ip, ua);
            return (user, secret);
        });

        if (result.User is null || result.Secret is null)
            return NotFound(new { message = "User not found." });

        var otpAuthUri = TotpService.BuildOtpAuthUri("CampusConnect", result.User.Email, result.Secret);
        return Ok(new
        {
            success = true,
            secret = result.Secret,
            otpAuthUri,
            twoFactorEnabled = result.User.TwoFactorEnabled,
            currentCodePreview = _env.IsDevelopment() ? TotpService.GetCurrentCode(result.Secret) : null
        });
    }

    [HttpPost("2fa/enable")]
    public async Task<IActionResult> EnableTwoFactor([FromBody] TwoFactorVerifyRequest request)
    {
        var authUserId = HttpContext.GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(authUserId))
            return Unauthorized(new { message = "Valid Bearer JWT token is required." });

        if (string.IsNullOrWhiteSpace(request.Code))
            return BadRequest(new { success = false, message = "6-digit verification code is required." });

        var ip = ClientIp;
        var ua = ClientUa;

        var outcome = await _store.MutateAsync<(string Status, List<string>? RecoveryCodes)>(db =>
        {
            var user = db.Users.FirstOrDefault(u => u.Id == authUserId);
            if (user is null) return ("not_found", null);
            if (string.IsNullOrWhiteSpace(user.PendingTwoFactorSecret)) return ("no_setup", null);

            if (!TotpService.VerifyCode(user.PendingTwoFactorSecret, request.Code.Trim(), 1))
                return ("invalid_code", null);

            var recoveryCodes = TotpService.GenerateRecoveryCodes(6);
            user.TwoFactorSecret = user.PendingTwoFactorSecret;
            user.PendingTwoFactorSecret = null;
            user.TwoFactorEnabled = true;
            user.RecoveryCodes = new List<string>(recoveryCodes);
            JsonDataStore.AddAuditLogUnsafe(db, authUserId, "2fa_enabled", "Enabled RFC 6238 TOTP two-factor authentication.", ip, ua);
            return ("ok", recoveryCodes);
        });

        return outcome.Status switch
        {
            "ok" => Ok(new
            {
                success = true,
                twoFactorEnabled = true,
                recoveryCodes = outcome.RecoveryCodes,
                message = "Two-factor authentication enabled! Save your single-use recovery codes securely."
            }),
            "no_setup" => BadRequest(new { success = false, message = "Initiate 2FA setup before verifying a code." }),
            "not_found" => NotFound(new { success = false, message = "User not found." }),
            _ => Unauthorized(new { success = false, message = "Invalid 6-digit TOTP code." })
        };
    }

    [HttpPost("2fa/disable")]
    public async Task<IActionResult> DisableTwoFactor([FromBody] TwoFactorDisableRequest request)
    {
        var authUserId = HttpContext.GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(authUserId))
            return Unauthorized(new { message = "Valid Bearer JWT token is required." });

        if (string.IsNullOrWhiteSpace(request.Password) && string.IsNullOrWhiteSpace(request.Code))
            return BadRequest(new { success = false, message = "Provide your current password or a valid 2FA/recovery code." });

        var ip = ClientIp;
        var ua = ClientUa;

        var outcome = await _store.MutateAsync<string>(db =>
        {
            var user = db.Users.FirstOrDefault(u => u.Id == authUserId);
            if (user is null) return "not_found";

            var passwordOk = !string.IsNullOrWhiteSpace(request.Password) && _hasher.Verify(request.Password, user.PasswordHash);
            var codeOk = false;
            if (!string.IsNullOrWhiteSpace(request.Code))
            {
                var trimmed = request.Code.Trim();
                codeOk = TotpService.VerifyCode(user.TwoFactorSecret, trimmed, 1) ||
                         user.RecoveryCodes.Any(c => string.Equals(c, trimmed, StringComparison.OrdinalIgnoreCase));
            }

            if (!passwordOk && !codeOk)
                return "unauthorized";

            user.TwoFactorEnabled = false;
            user.TwoFactorSecret = null;
            user.PendingTwoFactorSecret = null;
            user.RecoveryCodes.Clear();
            JsonDataStore.AddAuditLogUnsafe(db, authUserId, "2fa_disabled", "Disabled two-factor authentication.", ip, ua);
            return "ok";
        });

        if (outcome == "not_found") return NotFound(new { success = false, message = "User not found." });
        if (outcome == "unauthorized") return Unauthorized(new { success = false, message = "Invalid password or verification code." });
        return Ok(new { success = true, twoFactorEnabled = false, message = "Two-factor authentication has been disabled." });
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

        var ip = ClientIp;
        var ua = ClientUa;

        var outcome = await _store.MutateAsync<string>(db =>
        {
            var user = db.Users.FirstOrDefault(u => u.Id == authUserId);
            if (user is null) return "not_found";
            if (!_hasher.Verify(request.CurrentPassword, user.PasswordHash)) return "wrong_password";

            user.PasswordHash = _hasher.Hash(request.NewPassword);
            JsonDataStore.AddAuditLogUnsafe(db, authUserId, "password_changed", "Account password updated successfully.", ip, ua);
            return "ok";
        });

        if (outcome == "not_found")
            return NotFound(new { success = false, message = "User not found." });
        if (outcome == "wrong_password")
            return Unauthorized(new { success = false, message = "Current password is incorrect." });

        return Ok(new { success = true, message = "Password updated successfully." });
    }

    [HttpPost("verify-email/send")]
    public async Task<IActionResult> SendEmailVerification()
    {
        var authUserId = HttpContext.GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(authUserId))
            return Unauthorized(new { success = false, message = "Valid Bearer JWT token is required." });

        var code = RandomNumberGenerator.GetInt32(100000, 999999).ToString();
        var ip = ClientIp;
        var ua = ClientUa;

        var target = await _store.MutateAsync<(string Status, string Email, string Name)>(db =>
        {
            var user = db.Users.FirstOrDefault(u => u.Id == authUserId);
            if (user is null) return ("not_found", string.Empty, string.Empty);
            if (user.EmailVerified) return ("already_verified", user.Email, user.Name);

            user.EmailVerificationCodeHash = HashOtp(code);
            user.EmailVerificationExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(30).ToString("O");
            JsonDataStore.AddAuditLogUnsafe(db, user.Id, "email_verification_sent", $"Sent verification code to {user.Email}.", ip, ua);
            return ("ok", user.Email, user.Name);
        });

        if (target.Status == "not_found") return NotFound(new { success = false, message = "User not found." });
        if (target.Status == "already_verified") return Ok(new { success = true, emailVerified = true, message = "Email is already verified." });

        var sentViaSmtp = await _email.SendEmailAsync(
            target.Email,
            "CampusConnect — Verify your university email",
            $"<p>Hello {System.Net.WebUtility.HtmlEncode(target.Name)},</p><p>Your verification code is: <strong>{code}</strong></p><p>This code expires in 30 minutes.</p>",
            $"Verification code: {code} (expires in 30m)");

        return Ok(new
        {
            success = true,
            smtpConfigured = sentViaSmtp,
            previewCode = sentViaSmtp ? null : code,
            expiresInMinutes = 30,
            message = sentViaSmtp
                ? $"Verification code sent to {target.Email}."
                : "Verification code generated (SMTP not configured — showing demo preview code)."
        });
    }

    [HttpPost("verify-email/confirm")]
    public async Task<IActionResult> ConfirmEmailVerification([FromBody] VerifyEmailConfirmRequest request)
    {
        var authUserId = HttpContext.GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(authUserId))
            return Unauthorized(new { success = false, message = "Valid Bearer JWT token is required." });

        if (string.IsNullOrWhiteSpace(request.Code))
            return BadRequest(new { success = false, message = "Verification code is required." });

        var ip = ClientIp;
        var ua = ClientUa;

        var outcome = await _store.MutateAsync<string>(db =>
        {
            var user = db.Users.FirstOrDefault(u => u.Id == authUserId);
            if (user is null) return "not_found";
            if (user.EmailVerified) return "ok";

            if (string.IsNullOrWhiteSpace(user.EmailVerificationCodeHash) ||
                !DateTimeOffset.TryParse(user.EmailVerificationExpiresUtc, out var exp) ||
                exp <= DateTimeOffset.UtcNow)
            {
                return "expired";
            }

            if (!VerifyOtpHash(user.EmailVerificationCodeHash, request.Code))
                return "invalid";

            user.EmailVerified = true;
            user.EmailVerificationCodeHash = null;
            user.EmailVerificationExpiresUtc = null;
            JsonDataStore.AddAuditLogUnsafe(db, user.Id, "email_verified", $"Verified university email {user.Email}.", ip, ua);
            return "ok";
        });

        return outcome switch
        {
            "ok" => Ok(new { success = true, emailVerified = true, message = "University email verified successfully!" }),
            "expired" => BadRequest(new { success = false, message = "Verification code expired. Request a new code." }),
            "not_found" => NotFound(new { success = false, message = "User not found." }),
            _ => BadRequest(new { success = false, message = "Invalid verification code." })
        };
    }

    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || !InputSanitizer.IsValidEmail(request.Email))
            return BadRequest(new { success = false, message = "Please enter a valid university email address." });

        var cleanEmail = request.Email.Trim().ToLowerInvariant();
        const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        var rawToken = new string(Enumerable.Range(0, 6).Select(_ => chars[RandomNumberGenerator.GetInt32(chars.Length)]).ToArray());
        var ip = ClientIp;
        var ua = ClientUa;

        var foundUser = await _store.MutateAsync<(bool Found, string Name)>(db =>
        {
            var user = db.Users.FirstOrDefault(u => u.Email.Equals(cleanEmail, StringComparison.OrdinalIgnoreCase));
            if (user is null) return (false, string.Empty);

            user.PasswordResetTokenHash = HashOtp(rawToken);
            user.PasswordResetExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(15).ToString("O");
            JsonDataStore.AddAuditLogUnsafe(db, user.Id, "password_reset_requested", $"Issued 15-minute password reset token for {user.Email}.", ip, ua);
            return (true, user.Name);
        });

        if (!foundUser.Found)
        {
            // Prevent account enumeration
            return Ok(new
            {
                success = true,
                smtpConfigured = _email.IsSmtpConfigured,
                expiresInMinutes = 15,
                message = "If an account exists for that email, a 15-minute reset code has been dispatched."
            });
        }

        var sentViaSmtp = await _email.SendEmailAsync(
            cleanEmail,
            "CampusConnect — Password Reset Token",
            $"<p>Hello {System.Net.WebUtility.HtmlEncode(foundUser.Name)},</p><p>Your password reset token is: <strong>{rawToken}</strong></p><p>This token expires in 15 minutes.</p>",
            $"Password reset token: {rawToken} (expires in 15m)");

        return Ok(new
        {
            success = true,
            smtpConfigured = sentViaSmtp,
            expiresInMinutes = 15,
            resetTokenPreview = sentViaSmtp ? null : rawToken,
            message = sentViaSmtp
                ? $"A 15-minute password reset token has been sent to {cleanEmail}."
                : "Password reset token issued (SMTP not configured — showing demo preview token)."
        });
    }

    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrWhiteSpace(request.Token) ||
            string.IsNullOrWhiteSpace(request.NewPassword))
        {
            return BadRequest(new { success = false, message = "Email, reset token, and new password are required." });
        }

        if (request.NewPassword.Length < 6 || request.NewPassword.Length > 128)
            return BadRequest(new { success = false, message = "New password must be between 6 and 128 characters." });

        var cleanEmail = request.Email.Trim().ToLowerInvariant();
        var ip = ClientIp;
        var ua = ClientUa;

        var outcome = await _store.MutateAsync<string>(db =>
        {
            var user = db.Users.FirstOrDefault(u => u.Email.Equals(cleanEmail, StringComparison.OrdinalIgnoreCase));
            if (user is null) return "invalid";

            if (string.IsNullOrWhiteSpace(user.PasswordResetTokenHash) ||
                !DateTimeOffset.TryParse(user.PasswordResetExpiresUtc, out var exp) ||
                exp <= DateTimeOffset.UtcNow)
            {
                return "expired";
            }

            if (!VerifyOtpHash(user.PasswordResetTokenHash, request.Token))
                return "invalid";

            user.PasswordHash = _hasher.Hash(request.NewPassword);
            user.PasswordResetTokenHash = null;
            user.PasswordResetExpiresUtc = null;
            user.FailedLoginAttempts = 0;
            user.LockoutEndUtc = null;

            foreach (var s in db.Sessions.Where(s => s.UserId == user.Id && !s.IsRevoked))
                s.IsRevoked = true;

            JsonDataStore.AddAuditLogUnsafe(db, user.Id, "password_reset_completed", "Password reset via verified time-limited token; active sessions revoked.", ip, ua);
            return "ok";
        });

        return outcome switch
        {
            "ok" => Ok(new { success = true, message = "Password reset successful! You can now sign in with your new password." }),
            "expired" => BadRequest(new { success = false, message = "Reset token has expired. Request a new one." }),
            _ => BadRequest(new { success = false, message = "Invalid email or reset token." })
        };
    }
}
