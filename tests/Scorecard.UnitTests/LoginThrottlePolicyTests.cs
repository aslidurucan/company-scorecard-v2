using Scorecard.Domain.Identity;
using Shouldly;

namespace Scorecard.UnitTests;

/// <summary>Spec 0002, AC-3 and AC-4: each boundary one instant before and after (1 ms).</summary>
public class LoginThrottlePolicyTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Instant = TimeSpan.FromMilliseconds(1);
    private static readonly LoginThrottlePolicy Policy = LoginThrottlePolicy.Default;

    private static DateTimeOffset[] Times(params DateTimeOffset[] times) => times;

    [Fact]
    public void Default_HasTheSpecThresholds()
    {
        Policy.MaxFailures.ShouldBe(5);
        Policy.FailureWindow.ShouldBe(TimeSpan.FromMinutes(15));
        Policy.LockDuration.ShouldBe(TimeSpan.FromMinutes(15));
        Policy.MaxIpAttempts.ShouldBe(10);
        Policy.IpWindow.ShouldBe(TimeSpan.FromMinutes(1));
    }

    [Fact]
    public void ShouldLock_FourFailures_DoesNotLock() =>
        Policy.ShouldLock(Times(T0, T0, T0, T0), T0).ShouldBeFalse();

    [Fact]
    public void ShouldLock_FifthFailureInWindow_Locks() =>
        Policy.ShouldLock(Times(T0, T0, T0, T0, T0), T0).ShouldBeTrue();

    [Fact]
    public void ShouldLock_OldestFailureJustInsideWindow_Counts()
    {
        var now = T0 + TimeSpan.FromMinutes(15) - Instant;
        Policy.ShouldLock(Times(T0, T0, T0, T0, now), now).ShouldBeTrue();
    }

    [Fact]
    public void ShouldLock_OldFailuresJustOutsideWindow_AreNotCounted()
    {
        var now = T0 + TimeSpan.FromMinutes(15) + Instant;
        Policy.ShouldLock(Times(T0, T0, T0, T0, now), now).ShouldBeFalse();
    }

    /// <summary>Review round 1, M-1: the 5th attempt is still checked, the 6th in flight is refused unchecked.</summary>
    [Fact]
    public void IsOverBudget_FifthAttempt_IsChecked_SixthIsNot()
    {
        var five = Enumerable.Range(0, 5).Select(i => T0.AddSeconds(i)).ToArray();
        var six = Enumerable.Range(0, 6).Select(i => T0.AddSeconds(i)).ToArray();

        Policy.IsOverBudget(five, T0.AddSeconds(5)).ShouldBeFalse();
        Policy.IsOverBudget(six, T0.AddSeconds(5)).ShouldBeTrue();
    }

    [Fact]
    public void IsOverBudget_AttemptsOutsideWindow_AreNotCounted() =>
        Policy.IsOverBudget([.. Enumerable.Repeat(T0, 5), T0 + TimeSpan.FromMinutes(15)], T0 + TimeSpan.FromMinutes(15)).ShouldBeFalse();

    [Fact]
    public void LockedUntil_IsFifteenMinutesAfterTheLockingFailure() =>
        Policy.LockedUntil(T0).ShouldBe(T0 + TimeSpan.FromMinutes(15));

    [Fact]
    public void IsLocked_OneInstantBeforeTheEnd_IsLocked() =>
        Policy.IsLocked(T0 + TimeSpan.FromMinutes(15), T0 + TimeSpan.FromMinutes(15) - Instant).ShouldBeTrue();

    [Fact]
    public void IsLocked_OneInstantAfterTheEnd_IsOpen() =>
        Policy.IsLocked(T0 + TimeSpan.FromMinutes(15), T0 + TimeSpan.FromMinutes(15) + Instant).ShouldBeFalse();

    [Fact]
    public void IsLocked_NoLock_IsOpen() => Policy.IsLocked(null, T0).ShouldBeFalse();

    [Fact]
    public void IsIpLimited_TenAttemptsInAMinute_IsAccepted() =>
        Policy.IsIpLimited(Enumerable.Repeat(T0, 10).ToArray(), T0).ShouldBeFalse();

    [Fact]
    public void IsIpLimited_EleventhAttemptInAMinute_IsLimited() =>
        Policy.IsIpLimited(Enumerable.Repeat(T0, 11).ToArray(), T0).ShouldBeTrue();

    [Fact]
    public void IsIpLimited_AttemptsJustInsideTheMinute_Count()
    {
        var now = T0 + TimeSpan.FromMinutes(1) - Instant;
        Policy.IsIpLimited([.. Enumerable.Repeat(T0, 10), now], now).ShouldBeTrue();
    }

    [Fact]
    public void IsIpLimited_AttemptsJustOutsideTheMinute_DoNotCount()
    {
        var now = T0 + TimeSpan.FromMinutes(1) + Instant;
        Policy.IsIpLimited([.. Enumerable.Repeat(T0, 10), now], now).ShouldBeFalse();
    }

    [Fact]
    public void InWindow_KeepsOnlyRecentTimes() =>
        LoginThrottlePolicy.InWindow(Times(T0, T0 + TimeSpan.FromMinutes(10)), T0 + TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(15))
            .ShouldBe([T0 + TimeSpan.FromMinutes(10)]);
}
