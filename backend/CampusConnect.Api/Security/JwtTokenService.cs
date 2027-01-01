using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CampusConnect.Api.Data;
using CampusConnect.Api.Models;

namespace CampusConnect.Api.Security;

public sealed class JwtTokenService
{
    private readonly byte[] _secretBytes;
    private readonly string _issuer;
    private readonly string _audience;
    private readonly int _expiryHours;

    public JwtTokenService(IConfiguration configuration, IHostEnvironment env)
    {
        var envSecret = Environment.GetEnvironmentVariable("CAMPUS_JWT_SECRET");
        string secret;
        if (!string.IsNullOrWhiteSpace(envSecret))
        {
            secret = envSecret.Trim();
        }
        else if (env.IsProduction())
        {
            secret = LoadOrCreatePersistentKey(configuration, env)
                     ?? configuration["Jwt:Secret"]
                     ?? "CampusConnect-Fallback-HS256-Key-2026-DoNotUseInProd-123456";
        }
        else
        {
            secret = configuration["Jwt:Secret"] ?? "CampusConnect-Fallback-HS256-Key-2026-DoNotUseInProd-123456";
        }

        _secretBytes = Encoding.UTF8.GetBytes(secret);
        if (_secretBytes.Length < 32)
        {
            throw new InvalidOperationException("JWT secret must be at least 32 bytes for HS256 signing.");
        }
        _issuer = configuration["Jwt:Issuer"] ?? "CampusConnect.Api";
        _audience = configuration["Jwt:Audience"] ?? "CampusConnect.Client";
        _expiryHours = int.TryParse(configuration["Jwt:ExpiryHours"], out var hrs) && hrs > 0 ? hrs : 72;
    }

    private static string? LoadOrCreatePersistentKey(IConfiguration configuration, IHostEnvironment env)
    {
        try
        {
            var dataDir = JsonDataStore.ResolveDataDirectory(configuration, env);
            Directory.CreateDirectory(dataDir);
            var keyPath = Path.Combine(dataDir, "jwt.signing.key");
            if (File.Exists(keyPath))
            {
                var existing = File.ReadAllText(keyPath).Trim();
                if (Encoding.UTF8.GetByteCount(existing) >= 32)
                    return existing;
            }

            var generated = Base64UrlEncode(RandomNumberGenerator.GetBytes(48));
            var tmpPath = $"{keyPath}.{Guid.NewGuid():N}.tmp";
            File.WriteAllText(tmpPath, generated);
            File.Move(tmpPath, keyPath, overwrite: true);
            return generated;
        }
        catch
        {
            return null;
        }
    }

    public string CreateToken(UserEntity user, string? sessionId = null)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var exp = DateTimeOffset.UtcNow.AddHours(_expiryHours).ToUnixTimeSeconds();

        var header = new Dictionary<string, object>
        {
            ["alg"] = "HS256",
            ["typ"] = "JWT"
        };

        var payload = new Dictionary<string, object>
        {
            ["jti"] = Guid.NewGuid().ToString("N"),
            ["sub"] = user.Id,
            ["email"] = user.Email,
            ["name"] = user.Name,
            ["studentId"] = user.StudentId,
            ["role"] = string.IsNullOrWhiteSpace(user.Role) ? "Student" : user.Role,
            ["iss"] = _issuer,
            ["aud"] = _audience,
            ["nbf"] = now - 60,
            ["iat"] = now,
            ["exp"] = exp
        };

        if (!string.IsNullOrWhiteSpace(sessionId))
        {
            payload["sid"] = sessionId;
        }

        var headerSegment = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(header));
        var payloadSegment = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(payload));
        var signingInput = $"{headerSegment}.{payloadSegment}";
        var signature = ComputeHmacSha256(signingInput);
        return $"{signingInput}.{signature}";
    }

    public static string GenerateRefreshToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Base64UrlEncode(bytes);
    }

    public static string HashRefreshToken(string refreshToken)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken ?? string.Empty));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public ClaimsPrincipal? ValidateToken(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
            return null;

        var segments = token.Split('.');
        if (segments.Length != 3)
            return null;

        var signingInput = $"{segments[0]}.{segments[1]}";
        var expectedSig = ComputeHmacSha256Bytes(signingInput);
        byte[] actualSig;
        try
        {
            actualSig = Base64UrlDecode(segments[2]);
        }
        catch (FormatException)
        {
            return null;
        }

        if (!CryptographicOperations.FixedTimeEquals(expectedSig, actualSig))
            return null;

        try
        {
            var payloadJson = Base64UrlDecode(segments[1]);
            using var doc = JsonDocument.Parse(payloadJson);
            var root = doc.RootElement;

            var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (root.TryGetProperty("exp", out var expEl) && expEl.TryGetInt64(out var expUnix))
            {
                if (nowUnix >= expUnix)
                    return null;
            }

            if (root.TryGetProperty("nbf", out var nbfEl) && nbfEl.TryGetInt64(out var nbfUnix))
            {
                if (nowUnix + 60 < nbfUnix)
                    return null;
            }

            if (root.TryGetProperty("iss", out var issEl) && issEl.GetString() != _issuer)
                return null;

            if (root.TryGetProperty("aud", out var audEl) && audEl.GetString() != _audience)
                return null;

            var claims = new List<Claim>();
            if (root.TryGetProperty("sub", out var subEl) && subEl.GetString() is { } sub)
            {
                claims.Add(new Claim(ClaimTypes.NameIdentifier, sub));
                claims.Add(new Claim("sub", sub));
            }
            if (root.TryGetProperty("email", out var emailEl) && emailEl.GetString() is { } email)
            {
                claims.Add(new Claim(ClaimTypes.Email, email));
            }
            if (root.TryGetProperty("name", out var nameEl) && nameEl.GetString() is { } name)
            {
                claims.Add(new Claim(ClaimTypes.Name, name));
            }
            if (root.TryGetProperty("studentId", out var sidEl) && sidEl.GetString() is { } sid)
            {
                claims.Add(new Claim("studentId", sid));
            }
            if (root.TryGetProperty("role", out var roleEl) && roleEl.GetString() is { } role)
            {
                claims.Add(new Claim(ClaimTypes.Role, role));
                claims.Add(new Claim("role", role));
            }
            if (root.TryGetProperty("sid", out var sessionEl) && sessionEl.GetString() is { } sessionId)
            {
                claims.Add(new Claim("sid", sessionId));
            }

            var identity = new ClaimsIdentity(claims, "Bearer");
            return new ClaimsPrincipal(identity);
        }
        catch
        {
            return null;
        }
    }

    private byte[] ComputeHmacSha256Bytes(string input)
    {
        using var hmac = new HMACSHA256(_secretBytes);
        return hmac.ComputeHash(Encoding.UTF8.GetBytes(input));
    }

    private string ComputeHmacSha256(string input) => Base64UrlEncode(ComputeHmacSha256Bytes(input));

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] Base64UrlDecode(string input)
    {
        var padded = input.Replace('-', '+').Replace('_', '/');
        switch (padded.Length % 4)
        {
            case 2: padded += "=="; break;
            case 3: padded += "="; break;
        }
        return Convert.FromBase64String(padded);
    }
}
