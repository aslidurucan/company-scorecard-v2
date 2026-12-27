using Scorecard.Domain.Common;
using Shouldly;

namespace Scorecard.UnitTests;

/// <summary>Spec 0006, AC-7: months as text, in order, and at the far ends of the calendar.</summary>
public class PeriodTests
{
    [Theory]
    [InlineData("2026-12", 2026, 12)]
    [InlineData("0001-01", 1, 1)]
    [InlineData("9999-12", 9999, 12)]
    public void TryParse_ReadsAndWritesTheSameText(string text, int year, int month)
    {
        Period.TryParse(text, out var period).ShouldBeTrue();

        (period.Year, period.Month, period.ToString()).ShouldBe((year, month, text));
        period.FirstDay.ShouldBe(new DateOnly(year, month, 1));
        Period.Of(period.FirstDay.AddDays(27)).ShouldBe(period);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("2026-13")]
    [InlineData("2026-1")]
    [InlineData("2026-12-01")]
    [InlineData("12.2026")]
    [InlineData("0000-01")]
    [InlineData("Aralık 2026")]
    public void TryParse_AnythingElse_IsRefused(string? text) => Period.TryParse(text, out _).ShouldBeFalse();

    [Fact]
    public void AddMonths_CrossesTheYear()
    {
        var november = new Period(2026, 11);

        november.AddMonths(1).ShouldBe(new Period(2026, 12));
        november.AddMonths(2).ShouldBe(new Period(2027, 1));
        november.AddMonths(59).ShouldBe(new Period(2031, 10));
        new Period(2027, 1).MonthsSince(november).ShouldBe(2);
        (november < new Period(2027, 1)).ShouldBeTrue();
    }
}
