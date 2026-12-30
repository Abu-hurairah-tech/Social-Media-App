using System.Security.Cryptography;
using System.Text;

namespace CampusConnect.Api.Security;

/// <summary>
/// Pure C# RFC 4648 Base32 + RFC 6238 HMAC-SHA1 TOTP generator/verifier and recovery code factory.
/// Zero external dependencies.
/// </summary>
public static class TotpService
{
    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    private const int TimeStepSeconds = 30;
    private const int CodeDigits = 6;
    private const string RecoveryChars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public static string GenerateSecret(int numBytes = 20)
    {
        var bytes = RandomNumberGenerator.GetBytes(numBytes);
        return Base32Encode(bytes);
    }

    public static string GetCurrentCode(string base32Secret, DateTimeOffset? timestamp = null)
    {
        var now = timestamp ?? DateTimeOffset.UtcNow;
        var counter = now.ToUnixTimeSeconds() / TimeStepSeconds;
        return ComputeTotp(base32Secret, counter);
    }

    public static string ComputeTotp(string base32Secret, long counter)
    {
        var key = Base32Decode(base32Secret);
        var counterBytes = BitConverter.GetBytes(counter);
        if (BitConverter.IsLittleEndian)
            Array.Reverse(counterBytes);

        using var hmac = new HMACSHA1(key);
        var hash = hmac.ComputeHash(counterBytes);

        var offset = hash[^1] & 0x0F;
        var binary =
            ((hash[offset] & 0x7F) << 24) |
            ((hash[offset + 1] & 0xFF) << 16) |
            ((hash[offset + 2] & 0xFF) << 8) |
            (hash[offset + 3] & 0xFF);

        var otp = binary % (int)Math.Pow(10, CodeDigits);
        return otp.ToString().PadLeft(CodeDigits, '0');
    }

    public static bool VerifyCode(string? base32Secret, string? code, int allowedDriftSteps = 1, DateTimeOffset? timestamp = null)
    {
        if (string.IsNullOrWhiteSpace(base32Secret) || string.IsNullOrWhiteSpace(code))
            return false;

        var normalized = new string(code.Where(char.IsDigit).ToArray());
        if (normalized.Length != CodeDigits)
            return false;

        byte[] normalizedBytes = Encoding.ASCII.GetBytes(normalized);
        var now = timestamp ?? DateTimeOffset.UtcNow;
        var currentCounter = now.ToUnixTimeSeconds() / TimeStepSeconds;

        var matched = false;
        try
        {
            for (var delta = -allowedDriftSteps; delta <= allowedDriftSteps; delta++)
            {
                var candidate = ComputeTotp(base32Secret, currentCounter + delta);
                var candidateBytes = Encoding.ASCII.GetBytes(candidate);
                if (CryptographicOperations.FixedTimeEquals(candidateBytes, normalizedBytes))
                    matched = true;
            }
        }
        catch (FormatException)
        {
            return false;
        }

        return matched;
    }

    public static string BuildOtpAuthUri(string issuer, string accountEmail, string base32Secret)
    {
        var encIssuer = Uri.EscapeDataString(issuer);
        var encAccount = Uri.EscapeDataString(accountEmail);
        return $"otpauth://totp/{encIssuer}:{encAccount}?secret={base32Secret}&issuer={encIssuer}&algorithm=SHA1&digits={CodeDigits}&period={TimeStepSeconds}";
    }

    public static List<string> GenerateRecoveryCodes(int count = 6)
    {
        var codes = new List<string>(count);
        for (var i = 0; i < count; i++)
        {
            var sb = new StringBuilder(9);
            for (var j = 0; j < 8; j++)
            {
                if (j == 4) sb.Append('-');
                sb.Append(RecoveryChars[RandomNumberGenerator.GetInt32(RecoveryChars.Length)]);
            }
            codes.Add(sb.ToString());
        }
        return codes;
    }

    public static string Base32Encode(byte[] data)
    {
        if (data.Length == 0) return string.Empty;
        var sb = new StringBuilder((data.Length * 8 + 4) / 5);
        var buffer = 0;
        var bitsLeft = 0;
        foreach (var b in data)
        {
            buffer = (buffer << 8) | b;
            bitsLeft += 8;
            while (bitsLeft >= 5)
            {
                bitsLeft -= 5;
                sb.Append(Base32Alphabet[(buffer >> bitsLeft) & 0x1F]);
            }
        }
        if (bitsLeft > 0)
        {
            sb.Append(Base32Alphabet[(buffer << (5 - bitsLeft)) & 0x1F]);
        }
        return sb.ToString();
    }

    public static byte[] Base32Decode(string base32)
    {
        var clean = new string(base32.ToUpperInvariant().Where(c => c != '=' && !char.IsWhiteSpace(c) && c != '-').ToArray());
        if (clean.Length == 0) return Array.Empty<byte>();

        var output = new List<byte>(clean.Length * 5 / 8);
        var buffer = 0;
        var bitsLeft = 0;
        foreach (var c in clean)
        {
            var val = Base32Alphabet.IndexOf(c);
            if (val < 0)
                throw new FormatException($"Invalid Base32 character '{c}'.");
            buffer = (buffer << 5) | val;
            bitsLeft += 5;
            if (bitsLeft >= 8)
            {
                bitsLeft -= 8;
                output.Add((byte)((buffer >> bitsLeft) & 0xFF));
            }
        }
        return output.ToArray();
    }
}
