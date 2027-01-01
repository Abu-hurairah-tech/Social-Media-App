using CampusConnect.Api.Data;
using CampusConnect.Api.Models;
using CampusConnect.Api.Security;
using Microsoft.AspNetCore.Mvc;

namespace CampusConnect.Api.Controllers;

[ApiController]
[Route("api/uploads")]
public sealed class UploadsController : ControllerBase
{
    private const long MaxFileSizeBytes = 5 * 1024 * 1024; // 5 MB

    private static readonly Dictionary<string, string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".webp"] = "image/webp",
        [".gif"] = "image/gif",
        [".pdf"] = "application/pdf"
    };

    private static readonly HashSet<string> AllowedCategories = new(StringComparer.OrdinalIgnoreCase)
    {
        "post", "avatar", "cover", "marketplace", "group", "general"
    };

    private readonly JsonDataStore _store;
    private readonly string _uploadsDir;

    public UploadsController(JsonDataStore store, IConfiguration configuration, IHostEnvironment env)
    {
        _store = store;
        _uploadsDir = Path.Combine(JsonDataStore.ResolveDataDirectory(configuration, env), "uploads");
        Directory.CreateDirectory(_uploadsDir);
    }

    [HttpGet]
    public async Task<IActionResult> List()
    {
        var actor = await HttpContext.ResolveActorUserAsync(_store);
        var actorId = actor?.Id ?? HttpContext.ResolveActorUserId();
        var isPrivileged = actor is not null && (
            string.Equals(actor.Role, "Admin", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(actor.Role, "Faculty", StringComparison.OrdinalIgnoreCase));

        var files = await _store.ReadAsync(db =>
            db.UploadedFiles
                .Where(f => isPrivileged || string.Equals(f.UploaderId, actorId, StringComparison.Ordinal))
                .OrderByDescending(f => f.CreatedAt)
                .Take(100)
                .Select(f => f.Clone())
                .ToList());

        return Ok(files);
    }

    [HttpPost]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> Upload([FromForm] IFormFile? file, [FromForm] string? category = "post")
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(new { success = false, message = "Please select a file to upload." });
        }

        if (file.Length > MaxFileSizeBytes)
        {
            return BadRequest(new { success = false, message = "File exceeds the 5 MB upload limit." });
        }

        var ext = Path.GetExtension(file.FileName ?? string.Empty).ToLowerInvariant();
        if (!AllowedExtensions.TryGetValue(ext, out var expectedMime))
        {
            return BadRequest(new
            {
                success = false,
                message = "Unsupported file type. Allowed formats: PNG, JPG, JPEG, WebP, GIF, and PDF."
            });
        }

        // Read magic bytes header for strict content verification (blocks spoofed HTML/SVG/EXE)
        var header = new byte[12];
        await using (var peek = file.OpenReadStream())
        {
            var read = await peek.ReadAsync(header.AsMemory(0, header.Length));
            if (!MatchesMagicBytes(ext, header, read))
            {
                return BadRequest(new
                {
                    success = false,
                    message = $"File signature does not match {ext.TrimStart('.').ToUpperInvariant()} format. Upload rejected for security."
                });
            }
        }

        var safeCategory = !string.IsNullOrWhiteSpace(category) && AllowedCategories.Contains(category.Trim())
            ? category.Trim().ToLowerInvariant()
            : "post";

        Directory.CreateDirectory(_uploadsDir);
        var storedFileName = $"{Guid.NewGuid():N}{ext}";
        var diskPath = Path.Combine(_uploadsDir, storedFileName);

        await using (var outStream = new FileStream(diskPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            await file.CopyToAsync(outStream);
        }

        var uploaderId = HttpContext.ResolveActorUserId();
        var ip = HttpContext.ResolveClientIp();
        var ua = InputSanitizer.ClampText(Request.Headers.UserAgent.FirstOrDefault(), 180, "Web Client");

        var entity = await _store.MutateAsync<UploadedFileEntity>(db =>
        {
            var record = new UploadedFileEntity
            {
                Id = $"upl_{Guid.NewGuid().ToString("N")[..10]}",
                OriginalFileName = InputSanitizer.ClampText(Path.GetFileName(file.FileName), 180, storedFileName),
                StoredFileName = storedFileName,
                ContentType = expectedMime,
                SizeBytes = file.Length,
                UploaderId = uploaderId,
                Category = safeCategory,
                Url = $"uploads/{storedFileName}",
                CreatedAt = DateTime.UtcNow.ToString("O")
            };
            db.UploadedFiles.Insert(0, record);
            JsonDataStore.AddAuditLogUnsafe(db, uploaderId, "file_uploaded", $"Uploaded {record.OriginalFileName} ({record.ContentType}, {record.SizeBytes} bytes).", ip, ua);
            return record.Clone();
        });

        return StatusCode(StatusCodes.Status201Created, new
        {
            success = true,
            id = entity.Id,
            url = entity.Url,
            fileName = entity.OriginalFileName,
            contentType = entity.ContentType,
            sizeBytes = entity.SizeBytes,
            category = entity.Category
        });
    }

    private static bool MatchesMagicBytes(string ext, byte[] h, int read)
    {
        return ext switch
        {
            ".png" => read >= 8 &&
                      h[0] == 0x89 && h[1] == 0x50 && h[2] == 0x4E && h[3] == 0x47 &&
                      h[4] == 0x0D && h[5] == 0x0A && h[6] == 0x1A && h[7] == 0x0A,
            ".jpg" or ".jpeg" => read >= 3 &&
                      h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF,
            ".gif" => read >= 6 &&
                      h[0] == 0x47 && h[1] == 0x49 && h[2] == 0x46 && h[3] == 0x38 &&
                      (h[4] == 0x37 || h[4] == 0x39) && h[5] == 0x61,
            ".webp" => read >= 12 &&
                      h[0] == 0x52 && h[1] == 0x49 && h[2] == 0x46 && h[3] == 0x46 &&
                      h[8] == 0x57 && h[9] == 0x45 && h[10] == 0x42 && h[11] == 0x50,
            ".pdf" => read >= 4 &&
                      h[0] == 0x25 && h[1] == 0x50 && h[2] == 0x44 && h[3] == 0x46,
            _ => false
        };
    }
}
