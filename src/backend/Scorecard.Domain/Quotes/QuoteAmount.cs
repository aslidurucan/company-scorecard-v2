using System.Globalization;
using Scorecard.Domain.Common;

namespace Scorecard.Domain.Quotes;

/// <summary>
/// The limits of a quote's amount (spec 0004, Req 1): 0,01 to 999.999.999,99, at most two decimals. Reads the API's
/// text ("1250.50"); the Turkish spelling is the client's (plan 0004, Risks 4).
/// </summary>
public static class QuoteAmount
{
    public const decimal Minimum = 0.01m;
    public const decimal Maximum = 999_999_999.99m;

    private const int LongestText = 32;

    public static Money? Read(string field, string? text, FieldErrors errors)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            errors.Add(field, FieldReason.Required);
            return null;
        }

        // AllowDecimalPoint without AllowThousands: "1,250.50" and "1.250.000" are refused, never guessed.
        if (text.Length > LongestText
            || !decimal.TryParse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var amount)
            || decimal.Round(amount, 2) != amount)
        {
            errors.Add(field, FieldReason.Invalid);
            return null;
        }

        if (amount is < Minimum or > Maximum)
        {
            errors.Add(field, FieldReason.OutOfRange);
            return null;
        }

        return Money.Lira(amount);
    }
}
