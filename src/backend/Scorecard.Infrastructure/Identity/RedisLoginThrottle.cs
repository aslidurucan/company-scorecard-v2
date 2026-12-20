using Scorecard.Application.Identity;
using Scorecard.Domain.Identity;
using Scorecard.Infrastructure.Caching;
using StackExchange.Redis;

namespace Scorecard.Infrastructure.Identity;

/// <summary>
/// Brute-force counters in Redis (spec 0002, Req 3 and 4). Sorted-set members carry the TimeProvider time
/// they happened (microseconds); <see cref="LoginThrottlePolicy"/> decides from those times. Redis TTLs only
/// clean up. If Redis is unreachable this throws and sign-in answers 503: never unchecked sign-in.
/// </summary>
public sealed class RedisLoginThrottle(IConnectionMultiplexer redis, LoginThrottlePolicy policy) : ILoginThrottle
{
    private static readonly TimeSpan CleanupSlack = TimeSpan.FromMinutes(1);

    public async Task<IpAttempt> RegisterIpAttemptAsync(string ip, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var attempts = await AddAndReadAsync(CacheKeys.IpAttempts(ip), now, policy.IpWindow);
        if (!policy.IsIpLimited(attempts, now))
        {
            return new IpAttempt(Limited: false, FirstInWindow: false);
        }

        var window = now.ToUnixTimeMilliseconds() / (long)policy.IpWindow.TotalMilliseconds;
        var first = await redis.GetDatabase().StringSetAsync(
            CacheKeys.IpEvent(ip, window), "1", policy.IpWindow + CleanupSlack, When.NotExists);
        return new IpAttempt(Limited: true, FirstInWindow: first);
    }

    public async Task<bool> IsLockedAsync(string normalizedEmail, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var value = await redis.GetDatabase().StringGetAsync(CacheKeys.Lock(normalizedEmail));
        DateTimeOffset? until = value.TryParse(out long micros) ? FromMicros(micros) : null;
        return policy.IsLocked(until, now);
    }

    public async Task<bool> RegisterFailureAsync(string normalizedEmail, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var failuresKey = CacheKeys.Failures(normalizedEmail);
        var failures = await AddAndReadAsync(failuresKey, now, policy.FailureWindow);
        if (!policy.ShouldLock(failures, now))
        {
            return false;
        }

        var database = redis.GetDatabase();
        await database.StringSetAsync(
            CacheKeys.Lock(normalizedEmail), Micros(policy.LockedUntil(now)), policy.LockDuration + CleanupSlack);
        await database.KeyDeleteAsync(failuresKey);
        return true;
    }

    public Task ResetAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        redis.GetDatabase().KeyDeleteAsync(CacheKeys.Failures(normalizedEmail));

    private async Task<IReadOnlyList<DateTimeOffset>> AddAndReadAsync(string key, DateTimeOffset now, TimeSpan window)
    {
        var transaction = redis.GetDatabase().CreateTransaction();
        _ = transaction.SortedSetRemoveRangeByScoreAsync(key, double.NegativeInfinity, Micros(now - window));
        _ = transaction.SortedSetAddAsync(key, Guid.NewGuid().ToString("N"), Micros(now));
        var read = transaction.SortedSetRangeByScoreWithScoresAsync(key);
        _ = transaction.KeyExpireAsync(key, window + CleanupSlack);
        await transaction.ExecuteAsync();
        return (await read).Select(entry => FromMicros((long)entry.Score)).ToList();
    }

    private static long Micros(DateTimeOffset time) => (time.UtcTicks - DateTimeOffset.UnixEpoch.UtcTicks) / 10;

    private static DateTimeOffset FromMicros(long micros) => DateTimeOffset.UnixEpoch.AddTicks(micros * 10);
}
