using System.Globalization;
using Scorecard.Domain.Common;

namespace Scorecard.Domain.Quotes;

/// <summary>What a revision fixes: the amount, how long it holds, and the note.</summary>
public sealed record QuoteTerms(Money Amount, DateOnly ValidUntil, string? Note)
{
    public const int NoteMaxLength = 2000;

    /// <summary>Reads the three fields of a draft or a revision; null when any is refused.</summary>
    /// <param name="noteRequired">A revision says what changed (Req 7); a draft's scope note is optional (Req 1).</param>
    /// <param name="validUntil">The API's text, "2026-12-31".</param>
    public static QuoteTerms? Read(string? amount, string? validUntil, string? note, bool noteRequired, DateOnly today, FieldErrors errors)
    {
        DateOnly until = default;
        var money = QuoteAmount.Read(QuoteFields.Amount, amount, errors);
        if (string.IsNullOrWhiteSpace(validUntil))
        {
            errors.Add(QuoteFields.ValidUntil, FieldReason.Required);
        }
        else if (!DateOnly.TryParseExact(validUntil, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            errors.Add(QuoteFields.ValidUntil, FieldReason.Invalid);
        }
        else if (day < today)
        {
            errors.Add(QuoteFields.ValidUntil, FieldReason.Past);
        }
        else
        {
            until = day;
        }

        var text = errors.Text(QuoteFields.Note, note, NoteMaxLength, noteRequired);
        return errors.Any ? null : new QuoteTerms(money!.Value, until, text);
    }
}

/// <summary>The field names an error carries.</summary>
public static class QuoteFields
{
    public const string Customer = "customer";
    public const string Title = "title";
    public const string Amount = "amount";
    public const string ValidUntil = "validUntil";
    public const string Note = "note";
    public const string Owner = "owner";
    public const string Reason = "reason";
}

/// <summary>
/// One link of a quote's version chain, R0, R1, … (BR-3): append-only. The one exception is R0 while the quote is
/// still a draft (spec 0004, Req 6); a database trigger holds the same rule.
/// </summary>
public sealed class QuoteRevision : ITenantOwned
{
    private QuoteRevision()
    {
    }

    public Guid Id { get; private set; }

    public Guid OrganizationId { get; private set; }

    public Guid QuoteId { get; private set; }

    public int Number { get; private set; }

    /// <summary>The stored number; <see cref="Amount"/> is the same with its currency.</summary>
    public decimal AmountValue { get; private set; }

    public Money Amount => Money.Lira(AmountValue);

    public DateOnly ValidUntil { get; private set; }

    public string? Note { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>The quote's current revision number with its terms: R0 of a new quote, or the one just added.</summary>
    public static QuoteRevision For(Quote quote, QuoteTerms terms, DateTimeOffset now)
    {
        var revision = new QuoteRevision
        {
            Id = Guid.CreateVersion7(),
            OrganizationId = quote.OrganizationId,
            QuoteId = quote.Id,
            Number = quote.CurrentRevision,
            CreatedAt = now,
        };
        revision.Set(terms);
        return revision;
    }

    /// <summary>Replaces a draft's R0. Calling it for anything else is a programming error, not a user's.</summary>
    public void ReplaceDraft(Quote quote, QuoteTerms terms)
    {
        if (quote.Id != QuoteId || quote.Status != QuoteStatus.Taslak || Number != 0)
        {
            throw new InvalidOperationException("Only a draft's R0 can be replaced (BR-3).");
        }

        Set(terms);
    }

    private void Set(QuoteTerms terms)
    {
        AmountValue = terms.Amount.Amount;
        ValidUntil = terms.ValidUntil;
        Note = terms.Note;
    }
}
