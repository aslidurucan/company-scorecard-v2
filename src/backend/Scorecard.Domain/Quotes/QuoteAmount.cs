using Scorecard.Domain.Common;

namespace Scorecard.Domain.Quotes;

/// <summary>A quote's amount (spec 0004, Req 1): read and limited like every entered amount, <see cref="AmountText"/>.</summary>
public static class QuoteAmount
{
    public const decimal Minimum = AmountText.Minimum;
    public const decimal Maximum = AmountText.Maximum;

    public static Money? Read(string field, string? text, FieldErrors errors) => AmountText.Read(field, text, errors);
}
