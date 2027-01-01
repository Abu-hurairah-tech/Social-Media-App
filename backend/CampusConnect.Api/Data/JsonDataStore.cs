using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using CampusConnect.Api.Models;
using CampusConnect.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace CampusConnect.Api.Data;

/// <summary>
/// Thread-safe data access layer backed by a normalized SQLite relational database
/// via Entity Framework Core 10 (WAL mode + foreign keys + schema migration ledger).
/// Retains the JsonDataStore type name so existing controllers keep seamless DI compatibility,
/// and automatically imports legacy campusconnect.db.json files on first boot.
/// </summary>
public sealed class JsonDataStore
{
    private static readonly string[] ReactionKeys = { "like", "heart", "celebrate", "idea", "thinking" };

    public static readonly (string Id, string Description)[] MigrationDefinitions =
    {
        ("001_InitialRelationalSchema", "Normalized Users, Friendships, FriendRequests, Groups, Posts, Reactions, Comments, Chat, Marketplace, Orders, Notifications, Opportunities, Sessions, AuditLogs"),
        ("002_RbacModerationAndUploads", "Added Role, IsVerifiedScholar, ContentReports moderation queue, and UploadedFiles metadata table"),
        ("003_EmailVerificationAndReadReceipts", "Added EmailVerified/hash columns, PasswordReset token columns, Comment.UpdatedAt, and Message.ReadBy receipts")
    };

    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly ConcurrentDictionary<string, bool> _activeSessions = new(StringComparer.Ordinal);
    private readonly string _dbPath;
    private readonly string _legacyJsonPath;
    private readonly bool _isExternalVolumeConfigured;
    private readonly PasswordHasher _passwordHasher;
    private readonly ILogger<JsonDataStore> _logger;
    private readonly JsonSerializerOptions _jsonOptions;
    private readonly DbContextOptions<CampusDbContext> _dbOptions;
    private CampusDatabase _database = new();
    private List<string> _appliedMigrations = new();
    private bool _initialized;

    public JsonDataStore(
        IConfiguration configuration,
        IHostEnvironment env,
        PasswordHasher passwordHasher,
        ILogger<JsonDataStore> logger)
    {
        _passwordHasher = passwordHasher;
        _logger = logger;
        _legacyJsonPath = ResolveDatabasePath(configuration, env, out _isExternalVolumeConfigured);
        var dataDir = Path.GetDirectoryName(_legacyJsonPath) ?? env.ContentRootPath;

        var explicitSqlite = Environment.GetEnvironmentVariable("CAMPUS_SQLITE_PATH");
        _dbPath = !string.IsNullOrWhiteSpace(explicitSqlite)
            ? explicitSqlite.Trim()
            : Path.Combine(dataDir, "campusconnect.sqlite");

        _dbOptions = new DbContextOptionsBuilder<CampusDbContext>()
            .UseSqlite($"Data Source={_dbPath};Cache=Shared")
            .Options;

        _jsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.Never,
            WriteIndented = false
        };
    }

    public string DatabasePath => _dbPath;
    public string SqliteDbPath => _dbPath;
    public bool IsExternalVolumeConfigured => _isExternalVolumeConfigured;
    public IReadOnlyList<string> AppliedMigrations => _appliedMigrations;

    public long GetDatabaseSizeBytes()
    {
        try
        {
            var total = File.Exists(_dbPath) ? new FileInfo(_dbPath).Length : 0L;
            var wal = _dbPath + "-wal";
            if (File.Exists(wal)) total += new FileInfo(wal).Length;
            return total;
        }
        catch
        {
            return 0L;
        }
    }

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

    public CampusDbContext CreateDbContext() => new(_dbOptions);

    public async Task InitializeAsync()
    {
        await _lock.WaitAsync();
        try
        {
            if (_initialized) return;
            EnsureDirectory();
            _logger.LogInformation("Initializing EF Core 10 SQLite database at {DbPath} (externalVolume={ExternalVolume})", _dbPath, _isExternalVolumeConfigured);

            await using var ctx = CreateDbContext();
            await ctx.Database.EnsureCreatedAsync();
            await ctx.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA foreign_keys=ON;");

            await EnsureMigrationsLedgerAsync(ctx);

            var hasRows = await ctx.Users.AsNoTracking().AnyAsync();
            if (hasRows)
            {
                _database = await LoadFromSqliteUnsafeAsync(ctx);
                NormalizeAndRepairDatabase(_database);
                SyncActiveSessionsUnsafe(_database);
                _initialized = true;
                return;
            }

            // One-time import from legacy campusconnect.db.json if present
            if (File.Exists(_legacyJsonPath))
            {
                try
                {
                    var json = await File.ReadAllTextAsync(_legacyJsonPath);
                    var legacyOpts = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true };
                    var loaded = JsonSerializer.Deserialize<CampusDatabase>(json, legacyOpts);
                    if (loaded is not null && loaded.Users is { Count: > 0 })
                    {
                        _logger.LogInformation("Migrating legacy JSON data from {LegacyPath} into SQLite relational tables.", _legacyJsonPath);
                        _database = loaded;
                        NormalizeAndRepairDatabase(_database);
                        SyncActiveSessionsUnsafe(_database);
                        await PersistUnsafeAsync();
                        _initialized = true;
                        return;
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Legacy JSON migration failed; seeding fresh SQLite dataset.");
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

    private async Task EnsureMigrationsLedgerAsync(CampusDbContext ctx)
    {
        var existing = await ctx.SchemaMigrations.AsNoTracking().Select(m => m.MigrationId).ToListAsync();
        var set = new HashSet<string>(existing, StringComparer.Ordinal);
        var added = false;

        foreach (var (id, desc) in MigrationDefinitions)
        {
            if (set.Add(id))
            {
                ctx.SchemaMigrations.Add(new SchemaMigrationRow
                {
                    MigrationId = id,
                    Description = desc,
                    AppliedAt = DateTime.UtcNow.ToString("O")
                });
                added = true;
            }
        }

        if (added)
            await ctx.SaveChangesAsync();

        _appliedMigrations = await ctx.SchemaMigrations
            .AsNoTracking()
            .OrderBy(m => m.MigrationId)
            .Select(m => m.MigrationId)
            .ToListAsync();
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

    /// <summary>
    /// Queries paginated posts directly from SQLite via EF Core LINQ, hydrating reactions and comments
    /// only for the returned slice.
    /// </summary>
    public async Task<(List<PostEntity> Items, int TotalCount)> QueryPostsPagedAsync(
        int page,
        int limit,
        string? userId = null,
        string? category = null,
        string? groupId = null)
    {
        await InitializeAsync();
        await _lock.WaitAsync();
        try
        {
            await using var ctx = CreateDbContext();
            var query = ctx.Posts.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(userId))
                query = query.Where(p => p.AuthorId == userId);

            if (!string.IsNullOrWhiteSpace(groupId))
                query = query.Where(p => p.GroupId == groupId);

            if (!string.IsNullOrWhiteSpace(category))
            {
                var cat = category.Trim().ToLowerInvariant();
                query = query.Where(p =>
                    p.CourseCode.ToLower().Contains(cat) ||
                    p.TagsJson.ToLower().Contains(cat));
            }

            var totalCount = await query.CountAsync();
            var rows = await query
                .OrderByDescending(p => p.CreatedAt)
                .Skip((page - 1) * limit)
                .Take(limit)
                .ToListAsync();

            var postIds = rows.Select(r => r.Id).ToList();
            var reactions = await ctx.PostReactions
                .AsNoTracking()
                .Where(r => postIds.Contains(r.PostId))
                .ToListAsync();
            var comments = await ctx.Comments
                .AsNoTracking()
                .Where(c => postIds.Contains(c.PostId))
                .OrderBy(c => c.CreatedAt)
                .ToListAsync();
            var commentIds = comments.Select(c => c.Id).ToList();
            var commentReactions = await ctx.CommentReactions
                .AsNoTracking()
                .Where(cr => commentIds.Contains(cr.CommentId))
                .ToListAsync();

            var commentMap = BuildCommentsByPost(comments, commentReactions);
            var reactionMap = reactions.GroupBy(r => r.PostId).ToDictionary(g => g.Key, g => g.ToList());

            var items = rows.Select(r => MapPostRow(r, reactionMap, commentMap)).ToList();
            return (items, totalCount);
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
        await InitializeAsync();
        await _lock.WaitAsync();
        try
        {
            EnsureDirectory();
            _database = SeedDataFactory.Create(_passwordHasher);
            NormalizeAndRepairDatabase(_database);
            SyncActiveSessionsUnsafe(_database);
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

    private async Task<CampusDatabase> LoadFromSqliteUnsafeAsync(CampusDbContext ctx)
    {
        var userRows = await ctx.Users.AsNoTracking().ToListAsync();
        var friendships = await ctx.Friendships.AsNoTracking().ToListAsync();
        var friendReqs = await ctx.FriendRequests.AsNoTracking().ToListAsync();
        var groupRows = await ctx.Groups.AsNoTracking().ToListAsync();
        var groupMembers = await ctx.GroupMembers.AsNoTracking().ToListAsync();
        var postRows = await ctx.Posts.AsNoTracking().OrderByDescending(p => p.CreatedAt).ToListAsync();
        var postReactions = await ctx.PostReactions.AsNoTracking().ToListAsync();
        var commentRows = await ctx.Comments.AsNoTracking().OrderBy(c => c.CreatedAt).ToListAsync();
        var commentReactions = await ctx.CommentReactions.AsNoTracking().ToListAsync();
        var convRows = await ctx.Conversations.AsNoTracking().OrderByDescending(c => c.LastMessageTimestamp).ToListAsync();
        var convParts = await ctx.ConversationParticipants.AsNoTracking().ToListAsync();
        var msgRows = await ctx.Messages.AsNoTracking().OrderBy(m => m.Timestamp).ToListAsync();
        var marketRows = await ctx.MarketplaceItems.AsNoTracking().OrderByDescending(i => i.CreatedAt).ToListAsync();
        var adRows = await ctx.AdCampaigns.AsNoTracking().ToListAsync();
        var orderRows = await ctx.Orders.AsNoTracking().OrderByDescending(o => o.CreatedAt).ToListAsync();
        var notifRows = await ctx.Notifications.AsNoTracking().OrderByDescending(n => n.CreatedAt).ToListAsync();
        var oppRows = await ctx.Opportunities.AsNoTracking().OrderByDescending(o => o.CreatedAt).ToListAsync();
        var sessionRows = await ctx.Sessions.AsNoTracking().ToListAsync();
        var auditRows = await ctx.AuditLogs.AsNoTracking().OrderByDescending(a => a.CreatedAt).ToListAsync();
        var reportRows = await ctx.ContentReports.AsNoTracking().OrderByDescending(r => r.CreatedAt).ToListAsync();
        var fileRows = await ctx.UploadedFiles.AsNoTracking().OrderByDescending(f => f.CreatedAt).ToListAsync();

        var friendsByUser = friendships.GroupBy(f => f.UserId).ToDictionary(g => g.Key, g => g.Select(f => f.FriendId).ToList());
        var membersByGroup = groupMembers.GroupBy(gm => gm.GroupId).ToDictionary(g => g.Key, g => g.Select(gm => gm.UserId).ToList());
        var reactionsByPost = postReactions.GroupBy(r => r.PostId).ToDictionary(g => g.Key, g => g.ToList());
        var commentsByPost = BuildCommentsByPost(commentRows, commentReactions);
        var allComments = commentsByPost.Values.SelectMany(list => list).OrderBy(c => c.CreatedAt).ToList();
        var partsByConv = convParts.GroupBy(p => p.ConversationId).ToDictionary(g => g.Key, g => g.ToList());

        return new CampusDatabase
        {
            Users = userRows.Select(u => new UserEntity
            {
                Id = u.Id,
                Name = u.Name,
                Email = u.Email,
                PasswordHash = u.PasswordHash,
                Headline = u.Headline,
                Major = u.Major,
                Department = u.Department,
                Semester = u.Semester,
                University = u.University,
                Year = u.Year,
                Bio = u.Bio,
                Avatar = u.Avatar,
                CoverImage = u.CoverImage,
                StudentId = u.StudentId,
                Gpa = u.Gpa,
                Location = u.Location,
                Skills = Deserialize<List<string>>(u.SkillsJson) ?? new(),
                Courses = Deserialize<List<string>>(u.CoursesJson) ?? new(),
                Friends = friendsByUser.TryGetValue(u.Id, out var fl) ? fl : new(),
                SavedPostIds = Deserialize<List<string>>(u.SavedPostIdsJson) ?? new(),
                SkillEndorsements = Deserialize<Dictionary<string, List<string>>>(u.SkillEndorsementsJson) ?? new(),
                OpenToOpportunities = u.OpenToOpportunities,
                Role = string.IsNullOrWhiteSpace(u.Role) ? "Student" : u.Role,
                IsVerifiedScholar = u.IsVerifiedScholar,
                EmailVerified = u.EmailVerified,
                EmailVerificationCodeHash = u.EmailVerificationCodeHash,
                EmailVerificationExpiresUtc = u.EmailVerificationExpiresUtc,
                PasswordResetTokenHash = u.PasswordResetTokenHash,
                PasswordResetExpiresUtc = u.PasswordResetExpiresUtc,
                TwoFactorEnabled = u.TwoFactorEnabled,
                TwoFactorSecret = u.TwoFactorSecret,
                PendingTwoFactorSecret = u.PendingTwoFactorSecret,
                RecoveryCodes = Deserialize<List<string>>(u.RecoveryCodesJson) ?? new(),
                FailedLoginAttempts = u.FailedLoginAttempts,
                LockoutEndUtc = u.LockoutEndUtc,
                CreatedAt = u.CreatedAt
            }).ToList(),
            Posts = postRows.Select(p => MapPostRow(p, reactionsByPost, commentsByPost)).ToList(),
            Comments = allComments,
            FriendRequests = friendReqs.Select(fr => new FriendRequestEntity
            {
                Id = fr.Id, SenderId = fr.SenderId, ReceiverId = fr.ReceiverId, Status = fr.Status, CreatedAt = fr.CreatedAt
            }).ToList(),
            Groups = groupRows.Select(g => new GroupEntity
            {
                Id = g.Id, Name = g.Name, Code = g.Code, Category = g.Category, Description = g.Description,
                Banner = g.Banner, PostCount = g.PostCount, CreatorId = g.CreatorId, CreatedAt = g.CreatedAt,
                Members = membersByGroup.TryGetValue(g.Id, out var ml) ? ml : new()
            }).ToList(),
            Conversations = convRows.Select(c =>
            {
                var parts = partsByConv.TryGetValue(c.Id, out var pl) ? pl : new();
                return new ConversationEntity
                {
                    Id = c.Id, Type = c.Type, Name = c.Name, LastMessage = c.LastMessage,
                    LastMessageSnippet = c.LastMessageSnippet, LastMessageTimestamp = c.LastMessageTimestamp,
                    UnreadCount = c.UnreadCount,
                    Participants = parts.Select(p => p.UserId).ToList(),
                    UnreadByUser = parts.ToDictionary(p => p.UserId, p => p.UnreadCount)
                };
            }).ToList(),
            Messages = msgRows.Select(m => new MessageEntity
            {
                Id = m.Id, ConversationId = m.ConversationId, SenderId = m.SenderId, Text = m.Text,
                ReadBy = Deserialize<List<string>>(m.ReadByJson) ?? new() { m.SenderId },
                Timestamp = m.Timestamp
            }).ToList(),
            Marketplace = marketRows.Select(i => new MarketplaceItemEntity
            {
                Id = i.Id, Title = i.Title, Category = i.Category, Price = i.Price, Condition = i.Condition,
                CourseCode = i.CourseCode, SellerId = i.SellerId, SellerName = i.SellerName,
                Description = i.Description, Image = i.Image, Status = i.Status, IsSold = i.IsSold, CreatedAt = i.CreatedAt
            }).ToList(),
            AdCampaigns = adRows.Select(a => new AdCampaignEntity
            {
                Id = a.Id, Title = a.Title, SponsorName = a.SponsorName, Tagline = a.Tagline,
                TargetAudience = a.TargetAudience, Placement = a.Placement, BudgetTotal = a.BudgetTotal,
                BudgetSpent = a.BudgetSpent, Clicks = a.Clicks, Impressions = a.Impressions,
                Status = a.Status, CtaText = a.CtaText, CtaLink = a.CtaLink, Badge = a.Badge,
                Image = a.Image, CreatedAt = a.CreatedAt
            }).ToList(),
            Orders = orderRows.Select(o => new OrderEntity
            {
                Id = o.Id, TransactionId = o.TransactionId, UserId = o.UserId, ItemId = o.ItemId,
                ItemIds = Deserialize<List<string>>(o.ItemIdsJson) ?? new(),
                AdId = o.AdId, ItemTitle = o.ItemTitle, Amount = o.Amount, PaymentMethod = o.PaymentMethod,
                DeliveryType = o.DeliveryType, Status = o.Status, CreatedAt = o.CreatedAt
            }).ToList(),
            Notifications = notifRows.Select(n => new NotificationEntity
            {
                Id = n.Id, UserId = n.UserId, ActorId = n.ActorId, ActorName = n.ActorName,
                Type = n.Type, Message = n.Message, Link = n.Link, IsRead = n.IsRead, CreatedAt = n.CreatedAt
            }).ToList(),
            Opportunities = oppRows.Select(o => new OpportunityEntity
            {
                Id = o.Id, Title = o.Title, Organization = o.Organization, Type = o.Type,
                Location = o.Location, Stipend = o.Stipend, Description = o.Description, Deadline = o.Deadline,
                RequiredSkills = Deserialize<List<string>>(o.RequiredSkillsJson) ?? new(),
                PostedById = o.PostedById, PostedByName = o.PostedByName,
                ApplicantIds = Deserialize<List<string>>(o.ApplicantIdsJson) ?? new(),
                CreatedAt = o.CreatedAt
            }).ToList(),
            Sessions = sessionRows.Select(s => new UserSessionEntity
            {
                Id = s.Id, UserId = s.UserId, RefreshTokenHash = s.RefreshTokenHash, UserAgent = s.UserAgent,
                IpAddress = s.IpAddress, IsRevoked = s.IsRevoked, CreatedAt = s.CreatedAt,
                LastUsedAt = s.LastUsedAt, ExpiresAt = s.ExpiresAt
            }).ToList(),
            SecurityAuditLogs = auditRows.Select(a => new SecurityAuditEntity
            {
                Id = a.Id, UserId = a.UserId, EventType = a.EventType, Details = a.Details,
                IpAddress = a.IpAddress, UserAgent = a.UserAgent, CreatedAt = a.CreatedAt
            }).ToList(),
            Reports = reportRows.Select(r => new ContentReportEntity
            {
                Id = r.Id, TargetType = r.TargetType, TargetId = r.TargetId, PostId = r.PostId,
                TargetPreview = r.TargetPreview, ReporterId = r.ReporterId, ReporterName = r.ReporterName,
                Reason = r.Reason, Status = r.Status, ResolvedById = r.ResolvedById,
                ResolutionNote = r.ResolutionNote, CreatedAt = r.CreatedAt, ResolvedAt = r.ResolvedAt
            }).ToList(),
            UploadedFiles = fileRows.Select(f => new UploadedFileEntity
            {
                Id = f.Id, OriginalFileName = f.OriginalFileName, StoredFileName = f.StoredFileName,
                ContentType = f.ContentType, SizeBytes = f.SizeBytes, UploaderId = f.UploaderId,
                Category = f.Category, Url = f.Url, CreatedAt = f.CreatedAt
            }).ToList(),
            LastUpdated = DateTime.UtcNow.ToString("O")
        };
    }

    private Dictionary<string, List<CommentEntity>> BuildCommentsByPost(
        List<CommentRow> commentRows,
        List<CommentReactionRow> commentReactions)
    {
        var reactionsByComment = commentReactions
            .GroupBy(cr => cr.CommentId)
            .ToDictionary(g => g.Key, g => g.ToList());

        return commentRows
            .Select(c =>
            {
                var dict = new Dictionary<string, List<string>> { ["like"] = new() };
                if (reactionsByComment.TryGetValue(c.Id, out var rlist))
                {
                    foreach (var r in rlist)
                    {
                        if (!dict.TryGetValue(r.ReactionType, out var users))
                        {
                            users = new();
                            dict[r.ReactionType] = users;
                        }
                        if (!users.Contains(r.UserId)) users.Add(r.UserId);
                    }
                }
                return new CommentEntity
                {
                    Id = c.Id, PostId = c.PostId, AuthorId = c.AuthorId, Text = c.Text,
                    ParentCommentId = c.ParentCommentId, ParentId = c.ParentCommentId,
                    Reactions = dict, CreatedAt = c.CreatedAt, UpdatedAt = c.UpdatedAt
                };
            })
            .GroupBy(c => c.PostId)
            .ToDictionary(g => g.Key, g => g.OrderBy(c => c.CreatedAt).ToList());
    }

    private PostEntity MapPostRow(
        PostRow p,
        Dictionary<string, List<PostReactionRow>> reactionsByPost,
        Dictionary<string, List<CommentEntity>> commentsByPost)
    {
        var reactions = PostEntity.CreateEmptyReactions();
        if (reactionsByPost.TryGetValue(p.Id, out var rlist))
        {
            foreach (var r in rlist)
            {
                if (!reactions.TryGetValue(r.ReactionType, out var users))
                {
                    users = new();
                    reactions[r.ReactionType] = users;
                }
                if (!users.Contains(r.UserId)) users.Add(r.UserId);
            }
        }
        var comments = commentsByPost.TryGetValue(p.Id, out var clist)
            ? clist.Select(c => c.Clone()).ToList()
            : new List<CommentEntity>();

        return new PostEntity
        {
            Id = p.Id, AuthorId = p.AuthorId, Title = p.Title, CourseCode = p.CourseCode,
            Tags = Deserialize<List<string>>(p.TagsJson) ?? new(),
            Content = p.Content, Media = p.Media, CodeSnippet = p.CodeSnippet,
            Reactions = reactions, CommentsCount = comments.Count, SharesCount = p.SharesCount,
            GroupId = p.GroupId, OriginalPostId = p.OriginalPostId,
            OriginalPost = string.IsNullOrWhiteSpace(p.OriginalPostJson) ? null : Deserialize<OriginalPostEmbed>(p.OriginalPostJson),
            Comments = comments, CreatedAt = p.CreatedAt
        };
    }

    private async Task PersistUnsafeAsync()
    {
        EnsureDirectory();
        await using var ctx = CreateDbContext();
        await using var tx = await ctx.Database.BeginTransactionAsync();

        await ctx.Database.ExecuteSqlRawAsync("PRAGMA defer_foreign_keys = ON;");
        await ctx.Database.ExecuteSqlRawAsync(@"
            DELETE FROM CommentReactions;
            DELETE FROM Comments;
            DELETE FROM PostReactions;
            DELETE FROM Posts;
            DELETE FROM Messages;
            DELETE FROM ConversationParticipants;
            DELETE FROM Conversations;
            DELETE FROM GroupMembers;
            DELETE FROM Groups;
            DELETE FROM FriendRequests;
            DELETE FROM Friendships;
            DELETE FROM MarketplaceItems;
            DELETE FROM AdCampaigns;
            DELETE FROM Orders;
            DELETE FROM Notifications;
            DELETE FROM Opportunities;
            DELETE FROM Sessions;
            DELETE FROM AuditLogs;
            DELETE FROM ContentReports;
            DELETE FROM UploadedFiles;
            DELETE FROM Users;
        ");

        var userIds = new HashSet<string>(_database.Users.Select(u => u.Id), StringComparer.Ordinal);
        var postIds = new HashSet<string>(_database.Posts.Select(p => p.Id), StringComparer.Ordinal);
        var groupIds = new HashSet<string>(_database.Groups.Select(g => g.Id), StringComparer.Ordinal);
        var convIds = new HashSet<string>(_database.Conversations.Select(c => c.Id), StringComparer.Ordinal);

        // Users
        foreach (var u in _database.Users)
        {
            ctx.Users.Add(new UserRow
            {
                Id = u.Id, Name = u.Name, Email = u.Email, PasswordHash = u.PasswordHash,
                Headline = u.Headline, Major = u.Major, Department = u.Department, Semester = u.Semester,
                University = u.University, Year = u.Year, Bio = u.Bio, Avatar = u.Avatar,
                CoverImage = u.CoverImage, StudentId = u.StudentId, Gpa = u.Gpa, Location = u.Location,
                SkillsJson = Serialize(u.Skills), CoursesJson = Serialize(u.Courses),
                SavedPostIdsJson = Serialize(u.SavedPostIds), SkillEndorsementsJson = Serialize(u.SkillEndorsements),
                OpenToOpportunities = u.OpenToOpportunities,
                Role = string.IsNullOrWhiteSpace(u.Role) ? "Student" : u.Role,
                IsVerifiedScholar = u.IsVerifiedScholar,
                EmailVerified = u.EmailVerified,
                EmailVerificationCodeHash = u.EmailVerificationCodeHash,
                EmailVerificationExpiresUtc = u.EmailVerificationExpiresUtc,
                PasswordResetTokenHash = u.PasswordResetTokenHash,
                PasswordResetExpiresUtc = u.PasswordResetExpiresUtc,
                TwoFactorEnabled = u.TwoFactorEnabled, TwoFactorSecret = u.TwoFactorSecret,
                PendingTwoFactorSecret = u.PendingTwoFactorSecret,
                RecoveryCodesJson = Serialize(u.RecoveryCodes),
                FailedLoginAttempts = u.FailedLoginAttempts, LockoutEndUtc = u.LockoutEndUtc,
                CreatedAt = u.CreatedAt
            });
        }

        // Friendships
        var seenFriends = new HashSet<string>(StringComparer.Ordinal);
        foreach (var u in _database.Users)
        {
            foreach (var fid in u.Friends ?? new())
            {
                if (!userIds.Contains(fid)) continue;
                var key = $"{u.Id}|{fid}";
                if (seenFriends.Add(key))
                    ctx.Friendships.Add(new FriendshipRow { UserId = u.Id, FriendId = fid });
            }
        }

        // FriendRequests
        foreach (var fr in _database.FriendRequests)
        {
            if (!userIds.Contains(fr.SenderId) || !userIds.Contains(fr.ReceiverId)) continue;
            ctx.FriendRequests.Add(new FriendRequestRow
            {
                Id = fr.Id, SenderId = fr.SenderId, ReceiverId = fr.ReceiverId, Status = fr.Status, CreatedAt = fr.CreatedAt
            });
        }

        // Groups & Members
        foreach (var g in _database.Groups)
        {
            ctx.Groups.Add(new GroupRow
            {
                Id = g.Id, Name = g.Name, Code = g.Code, Category = g.Category, Description = g.Description,
                Banner = g.Banner, PostCount = g.PostCount, CreatorId = g.CreatorId, CreatedAt = g.CreatedAt
            });
            var seenMembers = new HashSet<string>(StringComparer.Ordinal);
            foreach (var mid in g.Members ?? new())
            {
                if (userIds.Contains(mid) && seenMembers.Add(mid))
                    ctx.GroupMembers.Add(new GroupMemberRow { GroupId = g.Id, UserId = mid });
            }
        }

        // Posts & Reactions
        foreach (var p in _database.Posts)
        {
            if (!userIds.Contains(p.AuthorId)) continue;
            ctx.Posts.Add(new PostRow
            {
                Id = p.Id, AuthorId = p.AuthorId, Title = p.Title, CourseCode = p.CourseCode,
                TagsJson = Serialize(p.Tags), Content = p.Content, Media = p.Media, CodeSnippet = p.CodeSnippet,
                CommentsCount = p.CommentsCount, SharesCount = p.SharesCount, GroupId = p.GroupId,
                OriginalPostId = p.OriginalPostId,
                OriginalPostJson = p.OriginalPost is null ? null : Serialize(p.OriginalPost),
                CreatedAt = p.CreatedAt
            });

            var seenReactors = new HashSet<string>(StringComparer.Ordinal);
            if (p.Reactions is not null)
            {
                foreach (var kv in p.Reactions)
                {
                    foreach (var uid in kv.Value ?? new())
                    {
                        if (userIds.Contains(uid) && seenReactors.Add(uid))
                        {
                            ctx.PostReactions.Add(new PostReactionRow { PostId = p.Id, UserId = uid, ReactionType = kv.Key });
                        }
                    }
                }
            }
        }

        // Comments & Comment Reactions
        var seenComments = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in _database.Comments)
        {
            if (!postIds.Contains(c.PostId) || !userIds.Contains(c.AuthorId) || !seenComments.Add(c.Id)) continue;
            ctx.Comments.Add(new CommentRow
            {
                Id = c.Id, PostId = c.PostId, AuthorId = c.AuthorId, Text = c.Text,
                ParentCommentId = c.ParentCommentId ?? c.ParentId, CreatedAt = c.CreatedAt, UpdatedAt = c.UpdatedAt
            });

            var seenCR = new HashSet<string>(StringComparer.Ordinal);
            if (c.Reactions is not null)
            {
                foreach (var kv in c.Reactions)
                {
                    foreach (var uid in kv.Value ?? new())
                    {
                        var key = $"{uid}|{kv.Key}";
                        if (userIds.Contains(uid) && seenCR.Add(key))
                        {
                            ctx.CommentReactions.Add(new CommentReactionRow { CommentId = c.Id, UserId = uid, ReactionType = kv.Key });
                        }
                    }
                }
            }
        }

        // Conversations & Participants
        foreach (var c in _database.Conversations)
        {
            ctx.Conversations.Add(new ConversationRow
            {
                Id = c.Id, Type = c.Type, Name = c.Name, LastMessage = c.LastMessage,
                LastMessageSnippet = c.LastMessageSnippet, LastMessageTimestamp = c.LastMessageTimestamp,
                UnreadCount = c.UnreadCount
            });
            var seenParts = new HashSet<string>(StringComparer.Ordinal);
            foreach (var uid in c.Participants ?? new())
            {
                if (userIds.Contains(uid) && seenParts.Add(uid))
                {
                    ctx.ConversationParticipants.Add(new ConversationParticipantRow
                    {
                        ConversationId = c.Id,
                        UserId = uid,
                        UnreadCount = c.UnreadByUser is not null && c.UnreadByUser.TryGetValue(uid, out var cnt) ? cnt : 0
                    });
                }
            }
        }

        // Messages
        foreach (var m in _database.Messages)
        {
            if (!convIds.Contains(m.ConversationId) || !userIds.Contains(m.SenderId)) continue;
            ctx.Messages.Add(new MessageRow
            {
                Id = m.Id, ConversationId = m.ConversationId, SenderId = m.SenderId, Text = m.Text,
                ReadByJson = Serialize(m.ReadBy is { Count: > 0 } ? m.ReadBy : new List<string> { m.SenderId }),
                Timestamp = m.Timestamp
            });
        }

        // Marketplace
        foreach (var i in _database.Marketplace)
        {
            ctx.MarketplaceItems.Add(new MarketplaceItemRow
            {
                Id = i.Id, Title = i.Title, Category = i.Category, Price = i.Price, Condition = i.Condition,
                CourseCode = i.CourseCode, SellerId = i.SellerId, SellerName = i.SellerName,
                Description = i.Description, Image = i.Image, Status = i.Status, IsSold = i.IsSold, CreatedAt = i.CreatedAt
            });
        }

        // Ads
        foreach (var a in _database.AdCampaigns)
        {
            ctx.AdCampaigns.Add(new AdCampaignRow
            {
                Id = a.Id, Title = a.Title, SponsorName = a.SponsorName, Tagline = a.Tagline,
                TargetAudience = a.TargetAudience, Placement = a.Placement, BudgetTotal = a.BudgetTotal,
                BudgetSpent = a.BudgetSpent, Clicks = a.Clicks, Impressions = a.Impressions,
                Status = a.Status, CtaText = a.CtaText, CtaLink = a.CtaLink, Badge = a.Badge,
                Image = a.Image, CreatedAt = a.CreatedAt
            });
        }

        // Orders (ensure unique TransactionId)
        var seenTxns = new HashSet<string>(StringComparer.Ordinal);
        foreach (var o in _database.Orders)
        {
            var txn = o.TransactionId;
            if (string.IsNullOrWhiteSpace(txn) || !seenTxns.Add(txn))
                txn = $"{txn}-{Guid.NewGuid().ToString("N")[..4]}";
            ctx.Orders.Add(new OrderRow
            {
                Id = o.Id, TransactionId = txn, UserId = o.UserId, ItemId = o.ItemId,
                ItemIdsJson = Serialize(o.ItemIds), AdId = o.AdId, ItemTitle = o.ItemTitle,
                Amount = o.Amount, PaymentMethod = o.PaymentMethod, DeliveryType = o.DeliveryType,
                Status = o.Status, CreatedAt = o.CreatedAt
            });
        }

        // Notifications
        foreach (var n in _database.Notifications)
        {
            ctx.Notifications.Add(new NotificationRow
            {
                Id = n.Id, UserId = n.UserId, ActorId = n.ActorId, ActorName = n.ActorName,
                Type = n.Type, Message = n.Message, Link = n.Link, IsRead = n.IsRead, CreatedAt = n.CreatedAt
            });
        }

        // Opportunities
        foreach (var o in _database.Opportunities)
        {
            ctx.Opportunities.Add(new OpportunityRow
            {
                Id = o.Id, Title = o.Title, Organization = o.Organization, Type = o.Type,
                Location = o.Location, Stipend = o.Stipend, Description = o.Description, Deadline = o.Deadline,
                RequiredSkillsJson = Serialize(o.RequiredSkills), PostedById = o.PostedById,
                PostedByName = o.PostedByName, ApplicantIdsJson = Serialize(o.ApplicantIds), CreatedAt = o.CreatedAt
            });
        }

        // Sessions
        foreach (var s in _database.Sessions)
        {
            if (!userIds.Contains(s.UserId)) continue;
            ctx.Sessions.Add(new SessionRow
            {
                Id = s.Id, UserId = s.UserId, RefreshTokenHash = s.RefreshTokenHash, UserAgent = s.UserAgent,
                IpAddress = s.IpAddress, IsRevoked = s.IsRevoked, CreatedAt = s.CreatedAt,
                LastUsedAt = s.LastUsedAt, ExpiresAt = s.ExpiresAt
            });
        }

        // AuditLogs
        foreach (var a in _database.SecurityAuditLogs)
        {
            ctx.AuditLogs.Add(new AuditLogRow
            {
                Id = a.Id, UserId = a.UserId, EventType = a.EventType, Details = a.Details,
                IpAddress = a.IpAddress, UserAgent = a.UserAgent, CreatedAt = a.CreatedAt
            });
        }

        // ContentReports
        foreach (var r in _database.Reports)
        {
            ctx.ContentReports.Add(new ContentReportRow
            {
                Id = r.Id, TargetType = r.TargetType, TargetId = r.TargetId, PostId = r.PostId,
                TargetPreview = r.TargetPreview, ReporterId = r.ReporterId, ReporterName = r.ReporterName,
                Reason = r.Reason, Status = r.Status, ResolvedById = r.ResolvedById,
                ResolutionNote = r.ResolutionNote, CreatedAt = r.CreatedAt, ResolvedAt = r.ResolvedAt
            });
        }

        // UploadedFiles
        foreach (var f in _database.UploadedFiles)
        {
            ctx.UploadedFiles.Add(new UploadedFileRow
            {
                Id = f.Id, OriginalFileName = f.OriginalFileName, StoredFileName = f.StoredFileName,
                ContentType = f.ContentType, SizeBytes = f.SizeBytes, UploaderId = f.UploaderId,
                Category = f.Category, Url = f.Url, CreatedAt = f.CreatedAt
            });
        }

        _ = groupIds;
        await ctx.SaveChangesAsync();
        await tx.CommitAsync();
    }

    private string Serialize<T>(T value) => JsonSerializer.Serialize(value, _jsonOptions);

    private T? Deserialize<T>(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return default;
        try { return JsonSerializer.Deserialize<T>(json, _jsonOptions); }
        catch { return default; }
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
        db.Reports ??= new();
        db.UploadedFiles ??= new();

        foreach (var user in db.Users)
        {
            user.Skills ??= new();
            user.Courses ??= new();
            user.Friends ??= new();
            user.SavedPostIds ??= new();
            user.SkillEndorsements ??= new();
            user.RecoveryCodes ??= new();
            if (string.IsNullOrWhiteSpace(user.Role))
            {
                user.Role = user.Id == "u1" ? "Admin" : (user.Id == "u2" ? "Faculty" : "Student");
            }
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

        foreach (var msg in db.Messages)
        {
            msg.ReadBy ??= new();
            if (!string.IsNullOrWhiteSpace(msg.SenderId) && !msg.ReadBy.Contains(msg.SenderId))
                msg.ReadBy.Add(msg.SenderId);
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
}
