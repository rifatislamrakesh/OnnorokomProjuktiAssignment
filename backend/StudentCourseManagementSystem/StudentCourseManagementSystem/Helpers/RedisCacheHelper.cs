using StackExchange.Redis;
using System.Text.Json;

namespace StudentCourseManagementSystem.Helpers;

public class RedisCacheHelper
{
    private readonly IConnectionMultiplexer? _redis;
    private readonly ILogger<RedisCacheHelper> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public RedisCacheHelper(IConfiguration config, ILogger<RedisCacheHelper> logger)
    {
        _logger = logger;
        var connectionString = DbConnectionHelper.GetRedisConnectionString(config);

        try
        {
            _redis = ConnectionMultiplexer.Connect(connectionString);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not connect to Redis at startup; continuing without cache.");
            _redis = null;
        }
    }

    public bool IsConnected => _redis?.IsConnected == true;

    public async Task<T?> GetAsync<T>(string key)
    {
        if (!IsConnected)
        {
            return default;
        }

        try
        {
            var db = _redis!.GetDatabase();
            var value = await db.StringGetAsync(key);
            if (!value.HasValue)
            {
                return default;
            }

            return JsonSerializer.Deserialize<T>(value!, JsonOptions);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis GET failed for key {Key}; falling back to database.", key);
            return default;
        }
    }

    public async Task SetAsync<T>(string key, T data, TimeSpan expiry)
    {
        if (!IsConnected)
        {
            return;
        }

        try
        {
            var db = _redis!.GetDatabase();
            var json = JsonSerializer.Serialize(data, JsonOptions);
            await db.StringSetAsync(key, json, expiry);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis SET failed for key {Key}.", key);
        }
    }

    public async Task RemoveAsync(string key)
    {
        if (!IsConnected)
        {
            return;
        }

        try
        {
            var db = _redis!.GetDatabase();
            await db.KeyDeleteAsync(key);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis DELETE failed for key {Key}.", key);
        }
    }
}
