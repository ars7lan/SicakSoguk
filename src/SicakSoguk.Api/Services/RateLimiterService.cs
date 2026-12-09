using StackExchange.Redis;

namespace SicakSoguk.Api.Services;

public sealed class RateLimitExceededException : Exception
{
    public RateLimitExceededException(string message) : base(message)
    {
    }
}

public sealed class RateLimiterService
{
    // Atomik sayaç artırma ve ilk istekte yaşam süresi (TTL) tanımlama Lua betiği
    private const string AtomicIncrementScript = """
        local current = redis.call('INCR', KEYS[1])
        if current == 1 then
            redis.call('PEXPIRE', KEYS[1], ARGV[1])
        end
        return current
        """;

    private readonly IConnectionMultiplexer _redis;
    private readonly ILogger<RateLimiterService> _logger;

    public RateLimiterService(
        IConnectionMultiplexer redis,
        ILogger<RateLimiterService> logger)
    {
        _redis = redis;
        _logger = logger;
    }

    public async Task<bool> IsAllowedAsync(string bucketKey, int maxRequests, int windowSeconds)
    {
        try
        {
            var db = _redis.GetDatabase();
            var count = (long)await db.ScriptEvaluateAsync(
                AtomicIncrementScript,
                keys: new RedisKey[] { bucketKey },
                values: new RedisValue[] { windowSeconds * 1000L });

            return count <= maxRequests;
        }
        catch (RedisException ex)
        {
            // Fail-Open stratejisi: Redis geçici olarak erişilemezse oyunu kilitleme, logla ve izin ver
            _logger.LogWarning(ex, "Redis rate-limit kontrolü başarısız oldu ({Key}), istek geçirildi.", bucketKey);
            return true;
        }
    }

    public async Task EnsureAllowedAsync(string bucketKey, int maxRequests, int windowSeconds)
    {
        bool allowed = await IsAllowedAsync(bucketKey, maxRequests, windowSeconds);
        if (!allowed)
        {
            throw new RateLimitExceededException(
                $"Çok hızlı işlem yapıyorsunuz. Lütfen {windowSeconds} saniye içinde tekrar deneyin.");
        }
    }
}
