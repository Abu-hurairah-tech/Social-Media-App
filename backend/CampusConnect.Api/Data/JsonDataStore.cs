using System.Text.Json;
using System.Text.Json.Serialization;
using CampusConnect.Api.Models;
using CampusConnect.Api.Security;

namespace CampusConnect.Api.Data;

public sealed class JsonDataStore
{
    private static readonly string[] ReactionKeys = { "like", "heart", "celebrate", "idea", "thinking" };

    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly string _dbPath;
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
        var relativeDb = configuration["Storage:DatabaseFile"] ?? "App_Data/campusconnect.db.json";
        _dbPath = Path.IsPathRooted(relativeDb)
            ? relativeDb
            : Path.Combine(env.ContentRootPath, relativeDb);

        _jsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.Never,
            WriteIndented = true
        };
    }

    public string DatabasePath => _dbPath;

    public async Task InitializeAsync()
    {
        await _lock.WaitAsync();
        try
        {
            if (_initialized) return;
            EnsureDirectory();
            CleanupStaleTempFiles();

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
            await PersistUnsafeAsync();
            return result;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<BootstrapResponse> ResetToSeedAsync(string? viewerUserId = null)
    {
        await _lock.WaitAsync();
        try
        {
            EnsureDirectory();
            _database = SeedDataFactory.Create(_passwordHasher);
            NormalizeAndRepairDatabase(_database);
            _initialized = true;
            await PersistUnsafeAsync();
            return BuildBootstrapUnsafe(viewerUserId);
        }
        finally
        {
            _lock.Release();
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

        foreach (var user in db.Users)
        {
            user.Skills ??= new();
            user.Courses ??= new();
            user.Friends ??= new();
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
        File.Move(tempPath, _dbPath, overwrite: true);
    }
}
