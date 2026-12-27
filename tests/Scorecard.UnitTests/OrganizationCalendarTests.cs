using Microsoft.Extensions.Time.Testing;
using Scorecard.Application.Common;
using Scorecard.Application.Quotes;
using Scorecard.Domain.Common;
using Scorecard.Domain.Quotes;
using Shouldly;

namespace Scorecard.UnitTests;

/// <summary>Spec 0004, AC-11: days turn at Istanbul's midnight (21:00 UTC), not at UTC's.</summary>
public class OrganizationCalendarTests
{
    private static readonly DateTimeOffset Midnight = new(2026, 12, 20, 21, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Today_TurnsAtIstanbulMidnight()
    {
        new OrganizationCalendar(new FakeTimeProvider(Midnight.AddTicks(-1))).Today.ShouldBe(new DateOnly(2026, 12, 20));
        new OrganizationCalendar(new FakeTimeProvider(Midnight)).Today.ShouldBe(new DateOnly(2026, 12, 21));
    }

    /// <summary>Spec 0006, AC-7 and AC-12: the month and the quarter turn with Istanbul's day as well.</summary>
    [Fact]
    public void MonthAndQuarter_TurnAtIstanbulMidnight()
    {
        var newYear = new DateTimeOffset(2026, 12, 31, 21, 0, 0, TimeSpan.Zero);
        var before = new OrganizationCalendar(new FakeTimeProvider(newYear.AddTicks(-1)));
        var after = new OrganizationCalendar(new FakeTimeProvider(newYear));

        (before.ThisMonth, before.ThisQuarter).ShouldBe((new Period(2026, 12), new Quarter(2026, 4)));
        (after.ThisMonth, after.ThisQuarter).ShouldBe((new Period(2027, 1), new Quarter(2027, 1)));
        OrganizationCalendar.EndOf(before.ThisQuarter).ShouldBe(newYear);
        OrganizationCalendar.StartOf(after.ThisQuarter).ShouldBe(newYear);
        OrganizationCalendar.StartOf(after.ThisQuarter).Offset.ShouldBe(TimeSpan.Zero); // the database takes UTC only
    }

    [Fact]
    public void Age_CountsCalendarDaysSinceOpening()
    {
        var opened = Quote.Open(Guid.NewGuid(), 2026, 1, Guid.NewGuid(), Guid.NewGuid(), "Pompa", Midnight.AddTicks(-1));

        QuoteDays.Age(opened, new DateOnly(2026, 12, 20)).ShouldBe(0);
        QuoteDays.Age(opened, new DateOnly(2026, 12, 21)).ShouldBe(1);
        QuoteDays.Age(opened, new DateOnly(2027, 1, 20)).ShouldBe(31);
    }

    [Fact]
    public void Expired_FromTheDayAfterTheLastValidDay()
    {
        var quote = Quote.Open(Guid.NewGuid(), 2026, 1, Guid.NewGuid(), Guid.NewGuid(), "Pompa", Midnight);
        var revision = QuoteRevision.For(quote, new QuoteTerms(Money.Lira(1), new DateOnly(2026, 12, 31), null), Midnight);

        QuoteDays.Expired(revision, new DateOnly(2026, 12, 31)).ShouldBeFalse();
        QuoteDays.Expired(revision, new DateOnly(2027, 1, 1)).ShouldBeTrue();
    }
}
