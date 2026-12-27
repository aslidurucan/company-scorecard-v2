using Scorecard.Domain.Common;

namespace Scorecard.Application.Common;

/// <summary>
/// "Today", the year and day differences as the organization sees them (docs/conventions.md, Data rules): the server's
/// clock in the organization's time zone, Europe/Istanbul until it becomes a setting.
/// </summary>
public sealed class OrganizationCalendar(TimeProvider clock)
{
    public static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");

    public DateTimeOffset Now => clock.GetUtcNow();

    public DateOnly Today => DayOf(Now);

    public Period ThisMonth => Period.Of(Today);

    public Quarter ThisQuarter => Quarter.From(Today);

    public static DateOnly DayOf(DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, Zone).DateTime);

    /// <summary>The instant <paramref name="day"/> begins, in UTC.</summary>
    public static DateTimeOffset StartOf(DateOnly day) => new(TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), Zone));

    /// <summary>The quarter's first instant.</summary>
    public static DateTimeOffset StartOf(Quarter quarter) => StartOf(quarter.FirstDay);

    /// <summary>The first instant after the quarter.</summary>
    public static DateTimeOffset EndOf(Quarter quarter) => StartOf(quarter.FirstDay.AddMonths(3));
}
