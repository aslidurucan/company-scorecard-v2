namespace Scorecard.Domain.Common;

/// <summary>A calendar quarter (Q1 = January–March). Fiscal-year quarters come with organization settings.</summary>
public readonly record struct Quarter
{
    public int Year { get; }
    public int Number { get; }

    public Quarter(int year, int number)
    {
        if (number is < 1 or > 4)
        {
            throw new ArgumentOutOfRangeException(nameof(number), number, "A quarter is 1 to 4.");
        }

        Year = year;
        Number = number;
    }

    public static Quarter From(DateOnly date) => new(date.Year, ((date.Month - 1) / 3) + 1);

    /// <summary>The quarter that contains <paramref name="instant"/> as seen in <paramref name="zone"/>.</summary>
    public static Quarter From(DateTimeOffset instant, TimeZoneInfo zone) =>
        From(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, zone).DateTime));

    public DateOnly FirstDay => new(Year, ((Number - 1) * 3) + 1, 1);

    public Quarter Previous() => Number == 1 ? new(Year - 1, 4) : new(Year, Number - 1);

    /// <summary>"2026-Q4" — the text the API carries.</summary>
    public string Code => FormattableString.Invariant($"{Year:0000}-Q{Number}");

    /// <summary>"2026 Q4" — the label the scorecard header shows.</summary>
    public string Label => $"{Year} Q{Number}";

    public override string ToString() => Label;
}
