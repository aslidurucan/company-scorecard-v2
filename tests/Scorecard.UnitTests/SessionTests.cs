using Scorecard.Domain.Identity;
using Shouldly;

namespace Scorecard.UnitTests;

/// <summary>Spec 0002, AC-7: 7 days idle and 30 days absolute, each one instant before and after.</summary>
public class SessionTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Instant = TimeSpan.FromMilliseconds(1);
    private static readonly SessionLifetime Lifetime = SessionLifetime.Default;

    private static Session NewSession() => Session.Open(Guid.NewGuid(), Guid.NewGuid(), T0);

    [Fact]
    public void Default_HasTheSpecLifetimes()
    {
        Lifetime.Access.ShouldBe(TimeSpan.FromMinutes(15));
        Lifetime.Idle.ShouldBe(TimeSpan.FromDays(7));
        Lifetime.Absolute.ShouldBe(TimeSpan.FromDays(30));
    }

    [Fact]
    public void Open_IsActive() => NewSession().IsActive(T0, Lifetime).ShouldBeTrue();

    [Fact]
    public void IsActive_OneInstantBeforeSevenDaysIdle_IsActive() =>
        NewSession().IsActive(T0 + TimeSpan.FromDays(7) - Instant, Lifetime).ShouldBeTrue();

    [Fact]
    public void IsActive_OneInstantAfterSevenDaysIdle_HasEnded() =>
        NewSession().IsActive(T0 + TimeSpan.FromDays(7) + Instant, Lifetime).ShouldBeFalse();

    [Fact]
    public void Touch_MovesTheIdleDeadline()
    {
        var session = NewSession();
        session.Touch(T0 + TimeSpan.FromDays(6));
        session.IsActive(T0 + TimeSpan.FromDays(12), Lifetime).ShouldBeTrue();
    }

    [Fact]
    public void IsActive_OneInstantBeforeThirtyDays_IsActiveWhenUsed()
    {
        var session = NewSession();
        for (var day = 6; day < 30; day += 6)
        {
            session.Touch(T0 + TimeSpan.FromDays(day));
        }

        session.IsActive(T0 + TimeSpan.FromDays(30) - Instant, Lifetime).ShouldBeTrue();
    }

    [Fact]
    public void IsActive_OneInstantAfterThirtyDays_HasEndedEvenWhenUsed()
    {
        var session = NewSession();
        for (var day = 6; day <= 30; day += 6)
        {
            session.Touch(T0 + TimeSpan.FromDays(day));
        }

        session.IsActive(T0 + TimeSpan.FromDays(30) + Instant, Lifetime).ShouldBeFalse();
    }

    [Fact]
    public void Revoke_EndsTheSession()
    {
        var session = NewSession();
        session.Revoke(T0, SessionRevokeReason.Logout);
        session.IsActive(T0, Lifetime).ShouldBeFalse();
        session.RevokeReason.ShouldBe(SessionRevokeReason.Logout);
    }

    [Fact]
    public void EndsAt_IsTheEarlierOfIdleAndAbsolute()
    {
        var session = NewSession();
        session.EndsAt(Lifetime).ShouldBe(T0 + TimeSpan.FromDays(7));
        session.Touch(T0 + TimeSpan.FromDays(28));
        session.EndsAt(Lifetime).ShouldBe(T0 + TimeSpan.FromDays(30));
    }
}
