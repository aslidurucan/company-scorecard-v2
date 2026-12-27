using System.Globalization;

namespace Scorecard.Domain.Common;

/// <summary>
/// A calendar month, "2026-12" (docs/domain.md, Dönem). Counts in whole months, so the distance and order of any two
/// readable months never leave the range of a date.
/// </summary>
public readonly record struct Period : IComparable<Period>
{
    private const string Format = "yyyy-MM";

    private readonly int months;

    public Period(int year, int month)
        : this(FirstDayOf(year, month))
    {
    }

    private Period(DateOnly day) => months = (day.Year * 12) + day.Month - 1;

    private Period(int months) => this.months = months;

    public int Year => months / 12;

    public int Month => (months % 12) + 1;

    /// <summary>How it is stored: the month's first day.</summary>
    public DateOnly FirstDay => FirstDayOf(Year, Month);

    public static Period Of(DateOnly day) => new(day);

    public static bool TryParse(string? text, out Period period)
    {
        var read = DateOnly.TryParseExact(text, Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day);
        period = read ? new Period(day) : default;
        return read;
    }

    public Period AddMonths(int count) => new(months + count);

    /// <summary>Whole months from <paramref name="earlier"/> to this one.</summary>
    public int MonthsSince(Period earlier) => months - earlier.months;

    public int CompareTo(Period other) => months.CompareTo(other.months);

    public static bool operator <(Period left, Period right) => left.months < right.months;

    public static bool operator >(Period left, Period right) => left.months > right.months;

    public static bool operator <=(Period left, Period right) => left.months <= right.months;

    public static bool operator >=(Period left, Period right) => left.months >= right.months;

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Year:0000}-{Month:00}");

    private static DateOnly FirstDayOf(int year, int month) => new(year, month, 1);
}
