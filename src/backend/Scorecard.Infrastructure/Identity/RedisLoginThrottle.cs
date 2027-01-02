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
public sealed class RedisLoginThrottle(IConnectionMultiplexer redis, LoginThrottlePolicy policy) : ILoginThrottle, IInvitationThrottle, IPasswordResetThrottle
{
    private static readonly TimeSpan CleanupSlack = TimeSpan.FromMinutes(1);

    public Task<IpAttempt> RegisterIpAttemptAsync(string ip, DateTimeOffset now, CancellationToken cancellationToken) =>
        RegisterIpAsync(CacheKeys.IpAttempts(ip), window => CacheKeys.IpEvent(ip, window), now);

    public Task<IpAttempt> RegisterInvitationAttemptAsync(string ip, DateTimeOffset now, CancellationToken cancellationToken) =>
        RegisterIpAsync(CacheKeys.InvitationIpAttempts(ip), window => CacheKeys.InvitationIpEvent(ip, window), now);

    public Task<IpAttempt> RegisterPasswordResetAttemptAsync(string ip, DateTimeOffset now, CancellationToken cancellationToken) =>
        RegisterIpAsync(CacheKeys.PasswordResetIpAttempts(ip), window => CacheKeys.PasswordResetIpEvent(ip, window), now);

    private async Task<IpAttempt> RegisterIpAsync(string attemptsKey, Func<long, string> eventKey, DateTimeOffset now)
    {
        var attempts = await AddAndReadAsync(attemptsKey, Guid.NewGuid().ToString("N"), now, policy.IpWindow);
        if (!policy.IsIpLimited(attempts, now))
        {
            return new IpAttempt(Limited: false, FirstInWindow: false);
        }

        var window = now.ToUnixTimeMilliseconds() / (long)policy.IpWindow.TotalMilliseconds;
        var first = await redis.GetDatabase().StringSetAsync(
            eventKey(window), "1", policy.IpWindow + CleanupSlack, When.NotExists);
        return new IpAttempt(Limited: true, FirstInWindow: first);
    }

    public async Task<AttemptReservation> ReserveAttemptAsync(string normalizedEmail, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // One MULTI: the lock is read and the attempt counted together, before any password is checked.
        var attemptId = Guid.NewGuid().ToString("N");
        var attemptsKey = CacheKeys.Attempts(normalizedEmail);
        var transaction = redis.GetDatabase().CreateTransaction();
        var lockValue = transaction.StringGetAsync(CacheKeys.Lock(normalizedEmail));
        var read = AddAndRead(transaction, attemptsKey, attemptId, now, policy.FailureWindow);
        await transaction.ExecuteAsync();

        DateTimeOffset? until = (await lockValue).TryParse(out long micros) ? FromMicros(micros) : null;
        if (policy.IsLocked(until, now))
        {
            await redis.GetDatabase().SortedSetRemoveAsync(attemptsKey, attemptId);
            return new AttemptReservation(ReservationStatus.Locked);
        }

        if (policy.IsOverBudget(Times(await read), now))
        {
            // Refused unchecked; it is not a failure of its own, so it leaves the count as it was.
            await redis.GetDatabase().SortedSetRemoveAsync(attemptsKey, attemptId);
            return new AttemptReservation(ReservationStatus.OverBudget);
        }

        return new AttemptReservation(ReservationStatus.Reserved, attemptId);
    }

    public async Task<bool> RegisterFailureAsync(string normalizedEmail, string attemptId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Only real failures decide the lock: attempts still being checked are in the budget set, not here
        // (review round 2, L-1). The attempt's id as member keeps a retried registration idempotent.
        var failuresKey = CacheKeys.Failures(normalizedEmail);
        var failures = await AddAndReadAsync(failuresKey, attemptId, now, policy.FailureWindow);
        if (!policy.ShouldLock(failures, now))
        {
            return false;
        }

        var database = redis.GetDatabase();
        await database.StringSetAsync(
            CacheKeys.Lock(normalizedEmail), Micros(policy.LockedUntil(now)), policy.LockDuration + CleanupSlack);
        await database.KeyDeleteAsync([failuresKey, (RedisKey)CacheKeys.Attempts(normalizedEmail)]);
        return true;
    }

    public Task ResetAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        redis.GetDatabase().KeyDeleteAsync([(RedisKey)CacheKeys.Failures(normalizedEmail), (RedisKey)CacheKeys.Attempts(normalizedEmail)]);

    public Task UnlockAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        redis.GetDatabase().KeyDeleteAsync(
        [
            (RedisKey)CacheKeys.Lock(normalizedEmail), (RedisKey)CacheKeys.Failures(normalizedEmail), (RedisKey)CacheKeys.Attempts(normalizedEmail),
        ]);

    private async Task<IReadOnlyList<DateTimeOffset>> AddAndReadAsync(string key, string member, DateTimeOffset now, TimeSpan window)
    {
        var transaction = redis.GetDatabase().CreateTransaction();
        var read = AddAndRead(transaction, key, member, now, window);
        await transaction.ExecuteAsync();
        return Times(await read);
    }

    /// <summary>Queues on a transaction: drop entries older than the window, add this one, read the rest.</summary>
    private static Task<SortedSetEntry[]> AddAndRead(ITransaction transaction, string key, string member, DateTimeOffset now, TimeSpan window)
    {
        _ = transaction.SortedSetRemoveRangeByScoreAsync(key, double.NegativeInfinity, Micros(now - window));
        _ = transaction.SortedSetAddAsync(key, member, Micros(now));
        var read = transaction.SortedSetRangeByScoreWithScoresAsync(key);
        _ = transaction.KeyExpireAsync(key, window + CleanupSlack);
        return read;
    }

    private static List<DateTimeOffset> Times(SortedSetEntry[] entries) =>
        entries.Select(entry => FromMicros((long)entry.Score)).ToList();

    private static long Micros(DateTimeOffset time) => (time.UtcTicks - DateTimeOffset.UnixEpoch.UtcTicks) / 10;

    private static DateTimeOffset FromMicros(long micros) => DateTimeOffset.UnixEpoch.AddTicks(micros * 10);
}
