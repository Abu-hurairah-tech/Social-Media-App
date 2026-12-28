using System.Text.Json;
using System.Text.Json.Serialization;
using CampusConnect.Api.Models;
using CampusConnect.Api.Security;

namespace CampusConnect.Api.Data;

public sealed class JsonDataStore
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly string _dbPath;
    private readonly PasswordHasher _passwordHasher;
    private readonly JsonSerializerOptions _jsonOptions;
    private CampusDatabase _database = new();
    private bool _initialized;

    public JsonDataStore(IConfiguration configuration, IHostEnvironment env, PasswordHasher passwordHasher)
    {
        _passwordHasher = passwordHasher;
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

            if (File.Exists(_dbPath))
            {
                try
                {
                    var json = await File.ReadAllTextAsync(_dbPath);
                    var loaded = JsonSerializer.Deserialize<CampusDatabase>(json, _jsonOptions);
                    if (loaded is not null && loaded.Users.Count > 0)
                    {
                        _database = loaded;
                        _initialized = true;
                        return;
                    }
                }
                catch
                {
                    // Fall back to fresh seed if database file is unreadable or corrupt
                }
            }

            _database = SeedDataFactory.Create(_passwordHasher);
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

    public async Task<BootstrapResponse> ResetToSeedAsync()
    {
        await _lock.WaitAsync();
        try
        {
            EnsureDirectory();
            _database = SeedDataFactory.Create(_passwordHasher);
            _initialized = true;
            await PersistUnsafeAsync();
            return BuildBootstrapUnsafe();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<BootstrapResponse> GetBootstrapAsync()
    {
        return await ReadAsync(_ => BuildBootstrapUnsafe());
    }

    private BootstrapResponse BuildBootstrapUnsafe() => new()
    {
        Users = _database.Users.Select(UserDto.FromEntity).ToList(),
        Posts = _database.Posts.OrderByDescending(p => p.CreatedAt).ToList(),
        Comments = _database.Comments.ToList(),
        FriendRequests = _database.FriendRequests.ToList(),
        Conversations = _database.Conversations.OrderByDescending(c => c.LastMessageTimestamp).ToList(),
        Messages = _database.Messages.OrderBy(m => m.Timestamp).ToList(),
        Groups = _database.Groups.ToList(),
        Marketplace = _database.Marketplace.OrderByDescending(i => i.CreatedAt).ToList(),
        AdCampaigns = _database.AdCampaigns.ToList(),
        Orders = _database.Orders.OrderByDescending(o => o.CreatedAt).ToList(),
        LastUpdated = _database.LastUpdated
    };

    private void EnsureDirectory()
    {
        var dir = Path.GetDirectoryName(_dbPath);
        if (!string.IsNullOrWhiteSpace(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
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
