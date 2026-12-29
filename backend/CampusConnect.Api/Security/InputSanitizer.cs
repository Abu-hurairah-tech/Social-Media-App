using System.Globalization;
using System.Text.RegularExpressions;

namespace CampusConnect.Api.Security;

public static class InputSanitizer
{
    private static readonly Regex EmailPattern = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled);
    private static readonly string[] DangerousSchemes = { "javascript:", "vbscript:", "data:" };

    public static string ClampText(string? value, int maxLength, string fallback = "")
    {
        if (string.IsNullOrWhiteSpace(value))
            return fallback;

        var trimmed = value.Trim();
        return trimmed.Length > maxLength ? trimmed[..maxLength] : trimmed;
    }

    public static bool IsValidEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return false;

        var trimmed = email.Trim();
        return trimmed.Length <= 254 && EmailPattern.IsMatch(trimmed);
    }

    public static string SanitizeSafeUrlOrPath(string? url, string fallback = "#")
    {
        if (string.IsNullOrWhiteSpace(url))
            return fallback;

        var trimmed = url.Trim();
        if (trimmed.Length > 500 || trimmed.StartsWith("//", StringComparison.Ordinal))
            return fallback;

        if (trimmed == "#")
            return "#";

        // Block control characters that could bypass scheme checks in browsers
        if (trimmed.Any(char.IsControl))
            return fallback;

        var lower = trimmed.ToLowerInvariant();
        foreach (var scheme in DangerousSchemes)
        {
            if (lower.StartsWith(scheme, StringComparison.Ordinal))
                return fallback;
        }

        if (lower.StartsWith("http://", StringComparison.Ordinal) ||
            lower.StartsWith("https://", StringComparison.Ordinal))
        {
            return Uri.TryCreate(trimmed, UriKind.Absolute, out var parsed) &&
                   (parsed.Scheme == Uri.UriSchemeHttp || parsed.Scheme == Uri.UriSchemeHttps)
                ? trimmed
                : fallback;
        }

        // Reject any other explicit URI scheme (e.g., file:, ftp:, blob:)
        var colonIndex = trimmed.IndexOf(':');
        if (colonIndex > -1)
        {
            var slashIndex = trimmed.IndexOf('/');
            if (slashIndex == -1 || colonIndex < slashIndex)
                return fallback;
        }

        return trimmed;
    }

    public static double SanitizeFiniteMoney(double? value, double min = 0.0, double max = 1_000_000.0, double fallback = 0.0)
    {
        if (value is null || !double.IsFinite(value.Value))
            return Math.Round(Math.Clamp(fallback, min, max), 2);

        return Math.Round(Math.Clamp(value.Value, min, max), 2);
    }

    public static string SanitizeGpa(string? gpa, string fallback = "3.50")
    {
        if (string.IsNullOrWhiteSpace(gpa))
            return fallback;

        if (double.TryParse(gpa.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) &&
            double.IsFinite(parsed) &&
            parsed >= 0.0 &&
            parsed <= 4.0)
        {
            return parsed.ToString("0.00", CultureInfo.InvariantCulture);
        }

        return fallback;
    }

    public static List<string> SanitizeStringList(IEnumerable<string>? list, int maxItems = 30, int maxItemLen = 64)
    {
        if (list is null)
            return new List<string>();

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();

        foreach (var raw in list)
        {
            if (result.Count >= maxItems)
                break;

            var cleaned = ClampText(raw, maxItemLen);
            if (string.IsNullOrEmpty(cleaned))
                continue;

            if (seen.Add(cleaned))
            {
                result.Add(cleaned);
            }
        }

        return result;
    }
}
