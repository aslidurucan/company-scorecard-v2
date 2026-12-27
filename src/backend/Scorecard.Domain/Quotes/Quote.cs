using System.Globalization;
using Scorecard.Domain.Common;

namespace Scorecard.Domain.Quotes;

/// <summary>
/// A numbered, versioned sales quote (spec 0004; BR-1, BR-2, BR-3). Amount, validity and note live on its revisions
/// only. Every change raises <see cref="Version"/>: a change based on an older one is refused.
/// </summary>
public sealed class Quote : ITenantOwned
{
    public const int TitleMaxLength = 200;
    public const int ClosingNoteMaxLength = 500;

    private Quote()
    {
    }

    public Guid Id { get; private set; }

    public Guid OrganizationId { get; private set; }

    /// <summary>The year the quote was opened in, in the organization's time zone.</summary>
    public int Year { get; private set; }

    /// <summary>From 1 per organization and year.</summary>
    public int Sequence { get; private set; }

    public Guid CustomerId { get; private set; }

    /// <summary>The user responsible for it.</summary>
    public Guid OwnerId { get; private set; }

    public string Title { get; private set; } = string.Empty;

    public QuoteStatus Status { get; private set; }

    /// <summary>The number of the last revision: the one whose amount and validity count (BR-3).</summary>
    public int CurrentRevision { get; private set; }

    public DateTimeOffset OpenedAt { get; private set; }

    public int Version { get; private set; }

    /// <summary>Set once, with one of the three final states.</summary>
    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>For a lost quote, always and only (BR-4).</summary>
    public LossReason? LossReason { get; private set; }

    /// <summary>Optional, for a lost or an abandoned quote.</summary>
    public string? ClosingNote { get; private set; }

    /// <summary>BR-1: three digits, four after 999.</summary>
    public string Number => NumberOf(Year, Sequence);

    public static string NumberOf(int year, int sequence) =>
        string.Create(CultureInfo.InvariantCulture, $"TKF-{year:0000}-{sequence:000}");

    public static Quote Open(Guid organizationId, int year, int sequence, Guid customerId, Guid ownerId, string title, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        OrganizationId = organizationId,
        Year = year,
        Sequence = sequence,
        CustomerId = customerId,
        OwnerId = ownerId,
        Title = title,
        Status = QuoteStatus.Taslak,
        CurrentRevision = 0,
        OpenedAt = now,
        Version = 1,
    };

    public bool CanEdit => Status == QuoteStatus.Taslak;

    public bool CanSend => Status is QuoteStatus.Taslak or QuoteStatus.Revizyonda;

    public bool CanRevise => Status is QuoteStatus.Gonderildi or QuoteStatus.Revizyonda;

    /// <summary>The contract amount is the one sent to the customer, so a quote under revision is sent first (spec 0006, Req 1).</summary>
    public bool CanWin => Status == QuoteStatus.Gonderildi;

    public bool CanLose => Status is QuoteStatus.Gonderildi or QuoteStatus.Revizyonda;

    public bool CanAbandon => !IsClosed;

    public bool IsClosed => ClosedAt is not null;

    /// <summary>Req 6: only a draft's fields change; the revision stays R0.</summary>
    public Result<Quote> EditDraft(Guid customerId, Guid ownerId, string title)
    {
        if (!CanEdit)
        {
            return Error.InvalidState;
        }

        CustomerId = customerId;
        OwnerId = ownerId;
        Title = title;
        Version++;
        return this;
    }

    /// <summary>TASLAK or REVİZYONDA → GÖNDERİLDİ (Req 5). The last day of the validity still counts.</summary>
    public Result<Quote> Send(DateOnly validUntil, DateOnly today)
    {
        if (!CanSend)
        {
            return Error.InvalidState;
        }

        if (validUntil < today)
        {
            var errors = new FieldErrors();
            errors.Add(QuoteFields.ValidUntil, FieldReason.Past);
            return errors.ToError();
        }

        Status = QuoteStatus.Gonderildi;
        Version++;
        return this;
    }

    /// <summary>GÖNDERİLDİ or REVİZYONDA → REVİZYONDA with the next revision number (Req 7).</summary>
    public Result<Quote> Revise()
    {
        if (!CanRevise)
        {
            return Error.InvalidState;
        }

        CurrentRevision++;
        Status = QuoteStatus.Revizyonda;
        Version++;
        return this;
    }

    /// <summary>GÖNDERİLDİ → KAZANILDI. An expired quote can be won too; the caller opens its job (BR-6).</summary>
    public Result<Quote> Win(DateTimeOffset now) => CanWin ? Close(QuoteStatus.Kazanildi, now) : Error.InvalidState;

    /// <summary>GÖNDERİLDİ or REVİZYONDA → KAYBEDİLDİ, never without a reason (BR-4).</summary>
    public Result<Quote> Lose(string? reason, string? note, DateTimeOffset now)
    {
        if (!CanLose)
        {
            return Error.InvalidState;
        }

        var errors = new FieldErrors();
        if (!LossReasons.TryParse(reason, out var code))
        {
            errors.Add(QuoteFields.Reason, string.IsNullOrWhiteSpace(reason) ? FieldReason.Required : FieldReason.Invalid);
        }

        var text = errors.Text(QuoteFields.Note, note, ClosingNoteMaxLength, required: false);
        if (errors.Any)
        {
            return errors.ToError();
        }

        LossReason = code;
        ClosingNote = text;
        return Close(QuoteStatus.Kaybedildi, now);
    }

    /// <summary>Any open state → VAZGEÇİLDİ.</summary>
    public Result<Quote> Abandon(string? note, DateTimeOffset now)
    {
        if (!CanAbandon)
        {
            return Error.InvalidState;
        }

        var errors = new FieldErrors();
        var text = errors.Text(QuoteFields.Note, note, ClosingNoteMaxLength, required: false);
        if (errors.Any)
        {
            return errors.ToError();
        }

        ClosingNote = text;
        return Close(QuoteStatus.Vazgecildi, now);
    }

    private Quote Close(QuoteStatus status, DateTimeOffset now)
    {
        Status = status;
        ClosedAt = now;
        Version++;
        return this;
    }
}
