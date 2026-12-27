using Scorecard.Domain.Common;
using Shouldly;

namespace Scorecard.UnitTests;

public class QuarterTests
{
    private static readonly TimeZoneInfo Istanbul = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");

    [Theory]
    [InlineData(2026, 1, 1, "2026 Q1")]
    [InlineData(2026, 3, 31, "2026 Q1")]
    [InlineData(2026, 4, 1, "2026 Q2")]
    [InlineData(2026, 9, 30, "2026 Q3")]
    [InlineData(2026, 10, 1, "2026 Q4")]
    [InlineData(2026, 12, 31, "2026 Q4")]
    public void From_Date_ReturnsCalendarQuarter(int year, int month, int day, string expected) =>
        Quarter.From(new DateOnly(year, month, day)).Label.ShouldBe(expected);

    [Fact]
    public void From_IstanbulNewYearBoundary_ReturnsNextQuarter()
    {
        // 2026-12-31 21:30 UTC is 2027-01-01 00:30 in Istanbul (UTC+3): already Q1 of 2027.
        var instant = new DateTimeOffset(2026, 12, 31, 21, 30, 0, TimeSpan.Zero);
        Quarter.From(instant, Istanbul).Label.ShouldBe("2027 Q1");
    }

    [Fact]
    public void From_IstanbulJustBeforeQuarterEnd_StaysInQuarter()
    {
        // 2026-09-30 20:59 UTC is 23:59 in Istanbul: still Q3.
        var instant = new DateTimeOffset(2026, 9, 30, 20, 59, 0, TimeSpan.Zero);
        Quarter.From(instant, Istanbul).Label.ShouldBe("2026 Q3");
    }

    /// <summary>Spec 0006, Req 8: the filter's quarters, going back over the year.</summary>
    [Fact]
    public void Previous_GoesBackOverTheYear()
    {
        var quarter = new Quarter(2027, 1);

        (quarter.FirstDay, quarter.Code).ShouldBe((new DateOnly(2027, 1, 1), "2027-Q1"));
        (quarter.Previous().FirstDay, quarter.Previous().Code).ShouldBe((new DateOnly(2026, 10, 1), "2026-Q4"));
        quarter.Previous().Previous().Code.ShouldBe("2026-Q3");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void Constructor_NumberOutOfRange_Throws(int number) =>
        Should.Throw<ArgumentOutOfRangeException>(() => new Quarter(2026, number));
}
