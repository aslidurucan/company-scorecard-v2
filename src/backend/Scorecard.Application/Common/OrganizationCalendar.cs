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

    public static DateOnly DayOf(DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, Zone).DateTime);
}
