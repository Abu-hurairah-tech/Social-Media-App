using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using CampusConnect.Api.Models;
using CampusConnect.Api.Security;

namespace CampusConnect.Api.Data;

public sealed class JsonDataStore
{
    private static readonly string[] ReactionKeys = { "like", "heart", "celebrate", "idea", "thinking" };

    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly ConcurrentDictionary<string, bool> _activeSessions = new(StringComparer.Ordinal);
    private readonly string _dbPath;
    private readonly bool _isExternalVolumeConfigured;
    private readonly PasswordHasher _passwordHasher;
    private readonly ILogger<JsonDataStore> _logger;
    private readonly JsonSerializerOptions _jsonOptions;
    private CampusDatabase _database = new();
    private bool _initialized;

    public JsonDataStore(
        IConfiguration configuration,
        IHostEnvironment env,
        PasswordHasher passwordHasher,
        ILogger<JsonDataStore> logger)
    {
        _passwordHasher = passwordHasher;
        _logger = logger;
        _dbPath = ResolveDatabasePath(configuration, env, out _isExternalVolumeConfigured);

        _jsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.Never,
            WriteIndented = true
        };
    }

    public string DatabasePath => _dbPath;
    public bool IsExternalVolumeConfigured => _isExternalVolumeConfigured;

    public static string ResolveDataDirectory(IConfiguration configuration, IHostEnvironment env)
    {
        var dbPath = ResolveDatabasePath(configuration, env, out _);
        return Path.GetDirectoryName(dbPath) ?? env.ContentRootPath;
    }

    public static string ResolveDatabasePath(IConfiguration configuration, IHostEnvironment env, out bool isExternalVolume)
    {
        var explicitDbPath = Environment.GetEnvironmentVariable("CAMPUS_DB_PATH");
        if (!string.IsNullOrWhiteSpace(explicitDbPath))
        {
            isExternalVolume = true;
            return explicitDbPath.Trim();
        }

        string?[] volumeDirCandidates =
        {
            Environment.GetEnvironmentVariable("CAMPUS_DATA_DIR"),
            Environment.GetEnvironmentVariable("RAILWAY_VOLUME_MOUNT_PATH"),
            Environment.GetEnvironmentVariable("RENDER_DISK_PATH")
        };

        foreach (var candidate in volumeDirCandidates)
        {
            if (!string.IsNullOrWhiteSpace(candidate))
            {
                isExternalVolume = true;
                return Path.Combine(candidate.Trim(), "campusconnect.db.json");
            }
        }

        isExternalVolume = false;
        var relativeDb = configuration["Storage:DatabaseFile"] ?? "App_Data/campusconnect.db.json";
        return Path.IsPathRooted(relativeDb)
            ? relativeDb
            : Path.Combine(env.ContentRootPath, relativeDb);
    }

    public async Task InitializeAsync()
    {
        await _lock.WaitAsync();
        try
        {
            if (_initialized) return;
            EnsureDirectory();
            CleanupStaleTempFiles();
            _logger.LogInformation("JsonDataStore initialized with database path {DbPath} (externalVolume={ExternalVolume})", _dbPath, _isExternalVolumeConfigured);

            if (File.Exists(_dbPath))
            {
                try
                {
                    var json = await File.ReadAllTextAsync(_dbPath);
                    var loaded = JsonSerializer.Deserialize<CampusDatabase>(json, _jsonOptions);
                    if (loaded is not null && loaded.Users is { Count: > 0 })
                    {
                        NormalizeAndRepairDatabase(loaded);
                        _database = loaded;
                        SyncActiveSessionsUnsafe(_database);
                        _initialized = true;
                        return;
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to load database file at {DbPath}; reseeding fresh dataset.", _dbPath);
                }
            }

            _database = SeedDataFactory.Create(_passwordHasher);
            NormalizeAndRepairDatabase(_database);
            SyncActiveSessionsUnsafe(_database);
            await PersistUnsafeAsync();
            _initialized = true;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<T> ReadAsync<T>(Func<CampusDatabase, T> reader)
    {
        await InitializeAsync();
        await _lock.WaitAsync();
        try
        {
            return reader(_database);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<T> MutateAsync<T>(Func<CampusDatabase, T> mutator)
    {
        await InitializeAsync();
        await _lock.WaitAsync();
        try
        {
            var result = mutator(_database);
            _database.LastUpdated = DateTime.UtcNow.ToString("O");
            SyncActiveSessionsUnsafe(_database);
            await PersistUnsafeAsync();
            return result;
        }
        finally
        {
            _lock.Release();
        }
    }

    public bool IsSessionActive(string? sessionId)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
            return false;
        return _activeSessions.TryGetValue(sessionId, out var active) && active;
    }

    public async Task<BootstrapResponse> ResetToSeedAsync(string? viewerUserId = null)
    {
        await _lock.WaitAsync();
        try
        {
            EnsureDirectory();
            _database = SeedDataFactory.Create(_passwordHasher);
            NormalizeAndRepairDatabase(_database);
            SyncActiveSessionsUnsafe(_database);
            _initialized = true;
            await PersistUnsafeAsync();
            return BuildBootstrapUnsafe(viewerUserId);
        }
        finally
        {
            _lock.Release();
        }
    }

    public static NotificationEntity? AddNotificationUnsafe(
        CampusDatabase db,
        string recipientUserId,
        string actorId,
        string actorName,
        string type,
        string message,
        string link = "index.html")
    {
        if (string.IsNullOrWhiteSpace(recipientUserId) ||
            string.Equals(recipientUserId, actorId, StringComparison.Ordinal))
        {
            return null;
        }

        db.Notifications ??= new();
        var notif = new NotificationEntity
        {
            Id = $"n_{Guid.NewGuid().ToString("N")[..8]}",
            UserId = recipientUserId,
            ActorId = actorId,
            ActorName = string.IsNullOrWhiteSpace(actorName) ? "Campus Member" : actorName,
            Type = type,
            Message = message,
            Link = link,
            IsRead = false,
            CreatedAt = DateTime.UtcNow.ToString("O")
        };
        db.Notifications.Insert(0, notif);

        // Cap notifications at 100 per recipient
        var userCount = 0;
        for (var i = db.Notifications.Count - 1; i >= 0; i--)
        {
            if (string.Equals(db.Notifications[i].UserId, recipientUserId, StringComparison.Ordinal))
                userCount++;
        }
        if (userCount > 100)
        {
            var removed = 0;
            var toRemove = userCount - 100;
            for (var i = db.Notifications.Count - 1; i >= 0 && removed < toRemove; i--)
            {
                if (string.Equals(db.Notifications[i].UserId, recipientUserId, StringComparison.Ordinal))
                {
                    db.Notifications.RemoveAt(i);
                    removed++;
                }
            }
        }
        return notif.Clone();
    }

    public static void AddAuditLogUnsafe(
        CampusDatabase db,
        string userId,
        string eventType,
        string details,
        string? ipAddress = null,
        string? userAgent = null)
    {
        db.SecurityAuditLogs ??= new();
        db.SecurityAuditLogs.Insert(0, new SecurityAuditEntity
        {
            Id = $"aud_{Guid.NewGuid().ToString("N")[..8]}",
            UserId = userId ?? string.Empty,
            EventType = eventType,
            Details = details,
            IpAddress = string.IsNullOrWhiteSpace(ipAddress) ? "unknown" : ipAddress,
            UserAgent = InputSanitizer.ClampText(userAgent, 180, string.Empty),
            CreatedAt = DateTime.UtcNow.ToString("O")
        });

        if (db.SecurityAuditLogs.Count > 200)
        {
            db.SecurityAuditLogs.RemoveRange(200, db.SecurityAuditLogs.Count - 200);
        }
    }

    private void SyncActiveSessionsUnsafe(CampusDatabase db)
    {
        _activeSessions.Clear();
        if (db.Sessions is null) return;
        var now = DateTimeOffset.UtcNow;
        foreach (var s in db.Sessions)
        {
            if (!s.IsRevoked && (!DateTimeOffset.TryParse(s.ExpiresAt, out var exp) || exp > now))
            {
                _activeSessions[s.Id] = true;
            }
        }
    }

    public async Task<BootstrapResponse> GetBootstrapAsync(string? viewerUserId = null)
    {
        return await ReadAsync(_ => BuildBootstrapUnsafe(viewerUserId));
    }

    private BootstrapResponse BuildBootstrapUnsafe(string? viewerUserId = null)
    {
        var effectiveViewer = string.IsNullOrWhiteSpace(viewerUserId) ? "u1" : viewerUserId;
        return new BootstrapResponse
        {
            Users = _database.Users.Select(UserDto.FromEntity).ToList(),
            Posts = _database.Posts.OrderByDescending(p => p.CreatedAt).Select(p => p.Clone()).ToList(),
            Comments = _database.Comments.Select(c => c.Clone()).ToList(),
            FriendRequests = _database.FriendRequests.Select(fr => fr.Clone()).ToList(),
            Conversations = _database.Conversations
                .OrderByDescending(c => c.LastMessageTimestamp)
                .Select(c => c.CloneForUser(effectiveViewer))
                .ToList(),
            Messages = _database.Messages.OrderBy(m => m.Timestamp).Select(m => m.Clone()).ToList(),
            Groups = _database.Groups.Select(g => g.Clone()).ToList(),
            Marketplace = _database.Marketplace.OrderByDescending(i => i.CreatedAt).Select(i => i.Clone()).ToList(),
            AdCampaigns = _database.AdCampaigns.Select(a => a.Clone()).ToList(),
            Orders = _database.Orders.OrderByDescending(o => o.CreatedAt).Select(o => o.Clone()).ToList(),
            Notifications = _database.Notifications
                .Where(n => string.Equals(n.UserId, effectiveViewer, StringComparison.Ordinal))
                .OrderByDescending(n => n.CreatedAt)
                .Select(n => n.Clone())
                .ToList(),
            Opportunities = _database.Opportunities
                .OrderByDescending(o => o.CreatedAt)
                .Select(o => o.Clone())
                .ToList(),
            LastUpdated = _database.LastUpdated
        };
    }

    private static void NormalizeAndRepairDatabase(CampusDatabase db)
    {
        db.Users ??= new();
        db.Posts ??= new();
        db.Comments ??= new();
        db.FriendRequests ??= new();
        db.Conversations ??= new();
        db.Messages ??= new();
        db.Groups ??= new();
        db.Marketplace ??= new();
        db.AdCampaigns ??= new();
        db.Orders ??= new();
        db.Notifications ??= new();
        db.Opportunities ??= new();
        db.Sessions ??= new();
        db.SecurityAuditLogs ??= new();

        foreach (var user in db.Users)
        {
            user.Skills ??= new();
            user.Courses ??= new();
            user.Friends ??= new();
            user.SavedPostIds ??= new();
            user.SkillEndorsements ??= new();
            user.RecoveryCodes ??= new();
            if (string.IsNullOrWhiteSpace(user.University) ||
                user.University.Contains("Pacific University", StringComparison.OrdinalIgnoreCase))
            {
                user.University = "Punjab University";
            }
        }

        foreach (var opp in db.Opportunities)
        {
            opp.RequiredSkills ??= new();
            opp.ApplicantIds ??= new();
            if (string.Equals(opp.Organization, "Pacific Systems Lab", StringComparison.OrdinalIgnoreCase))
                opp.Organization = "Punjab Systems Lab";
        }

        foreach (var comment in db.Comments)
        {
            comment.Reactions ??= new();
            if (!comment.Reactions.ContainsKey("like") || comment.Reactions["like"] is null)
                comment.Reactions["like"] = new();
            if (comment.ParentCommentId is null && comment.ParentId is not null)
                comment.ParentCommentId = comment.ParentId;
            if (comment.ParentId is null && comment.ParentCommentId is not null)
                comment.ParentId = comment.ParentCommentId;
        }

        var commentsByPost = db.Comments
            .GroupBy(c => c.PostId)
            .ToDictionary(g => g.Key, g => g.OrderBy(c => c.CreatedAt).ToList());

        foreach (var post in db.Posts)
        {
            post.Tags ??= new();
            post.Reactions ??= PostEntity.CreateEmptyReactions();
            foreach (var key in ReactionKeys)
            {
                if (!post.Reactions.ContainsKey(key) || post.Reactions[key] is null)
                    post.Reactions[key] = new();
            }

            post.Comments = commentsByPost.TryGetValue(post.Id, out var list) ? list : new List<CommentEntity>();
            post.CommentsCount = post.Comments.Count;
        }

        foreach (var group in db.Groups)
        {
            group.Members ??= new();
        }

        foreach (var conv in db.Conversations)
        {
            conv.Participants ??= new();
            conv.UnreadByUser ??= new();
            if (string.IsNullOrEmpty(conv.LastMessageSnippet))
                conv.LastMessageSnippet = conv.LastMessage ?? string.Empty;
            if (conv.UnreadByUser.Count == 0 && conv.Participants.Count > 0)
            {
                for (var i = 0; i < conv.Participants.Count; i++)
                {
                    conv.UnreadByUser[conv.Participants[i]] = i == 0 ? conv.UnreadCount : 0;
                }
            }
        }

        foreach (var item in db.Marketplace)
        {
            var isSold = item.IsSold || string.Equals(item.Status, "sold", StringComparison.OrdinalIgnoreCase);
            item.IsSold = isSold;
            item.Status = isSold ? "sold" : "available";
        }

        foreach (var order in db.Orders)
        {
            order.ItemIds ??= new();
            if (order.ItemIds.Count == 0 && !string.IsNullOrWhiteSpace(order.ItemId))
                order.ItemIds.Add(order.ItemId);
        }
    }

    private void EnsureDirectory()
    {
        var dir = Path.GetDirectoryName(_dbPath);
        if (!string.IsNullOrWhiteSpace(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }
    }

    private void CleanupStaleTempFiles()
    {
        var dir = Path.GetDirectoryName(_dbPath);
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
            return;

        var prefix = Path.GetFileName(_dbPath) + ".";
        foreach (var file in Directory.EnumerateFiles(dir, "*.tmp"))
        {
            if (Path.GetFileName(file).StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(file); } catch { }
            }
        }
    }

    private async Task PersistUnsafeAsync()
    {
        EnsureDirectory();
        var tempPath = $"{_dbPath}.{Guid.NewGuid():N}.tmp";
        var json = JsonSerializer.Serialize(_database, _jsonOptions);
        await File.WriteAllTextAsync(tempPath, json);

        try
        {
            const int maxAttempts = 5;
            for (var attempt = 0; attempt < maxAttempts; attempt++)
            {
                try
                {
                    File.Move(tempPath, _dbPath, overwrite: true);
                    return;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < maxAttempts - 1)
                {
                    await Task.Delay(15 * (attempt + 1));
                }
            }
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch { }
            }
        }
    }
}
