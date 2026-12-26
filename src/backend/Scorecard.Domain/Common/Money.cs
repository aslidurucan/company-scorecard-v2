using System.Globalization;

namespace Scorecard.Domain.Common;

/// <summary>An amount in the organization's currency; v1 has one, Turkish lira (docs/conventions.md, Data rules).</summary>
public readonly record struct Money(decimal Amount, string Currency)
{
    public const string TurkishLira = "TRY";

    public static Money Lira(decimal amount) => new(amount, TurkishLira);

    /// <summary>The API's text: "395000.00", whatever the thread's culture.</summary>
    public string ToApiText() => Amount.ToString("0.00", CultureInfo.InvariantCulture);
}
