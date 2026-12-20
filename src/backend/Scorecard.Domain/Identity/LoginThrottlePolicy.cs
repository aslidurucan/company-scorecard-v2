namespace Scorecard.Domain.Identity;

/// <summary>
/// Brute-force rules (spec 0002, Req 3 and 4), pure: callers pass the attempt times they stored and the
/// current time from TimeProvider. A time counts while it is younger than the window (strictly).
/// Thresholds come from configuration (spec 0002, Constraints; B-3); <see cref="Default"/> holds the spec's.
/// </summary>
public sealed record LoginThrottlePolicy(int MaxFailures, TimeSpan FailureWindow, TimeSpan LockDuration, int MaxIpAttempts, TimeSpan IpWindow)
{
    public static LoginThrottlePolicy Default { get; } =
        new(5, TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(15), 10, TimeSpan.FromMinutes(1));

    public static IReadOnlyList<DateTimeOffset> InWindow(IEnumerable<DateTimeOffset> times, DateTimeOffset now, TimeSpan window) =>
        times.Where(time => time > now - window).ToList();

    /// <summary>True when the failures since the last success, inside the window, reach the limit.</summary>
    public bool ShouldLock(IEnumerable<DateTimeOffset> failures, DateTimeOffset now) =>
        InWindow(failures, now, FailureWindow).Count >= MaxFailures;

    /// <summary>
    /// True when this attempt, counted before its password is checked, is past the limit: the attempts in the
    /// window (failures and ones still being checked, this one included) exceed it. Such an attempt is refused
    /// unchecked, so concurrent attempts never verify more than the limit (review round 1, M-1).
    /// </summary>
    public bool IsOverBudget(IEnumerable<DateTimeOffset> attempts, DateTimeOffset now) =>
        InWindow(attempts, now, FailureWindow).Count > MaxFailures;

    public DateTimeOffset LockedUntil(DateTimeOffset lockingFailure) => lockingFailure + LockDuration;

    public bool IsLocked(DateTimeOffset? lockedUntil, DateTimeOffset now) => lockedUntil is { } until && now < until;

    /// <summary>True when the attempts inside the IP window (this one included) exceed the limit.</summary>
    public bool IsIpLimited(IEnumerable<DateTimeOffset> attempts, DateTimeOffset now) =>
        InWindow(attempts, now, IpWindow).Count > MaxIpAttempts;
}
