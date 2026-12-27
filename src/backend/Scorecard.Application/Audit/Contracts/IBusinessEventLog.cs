namespace Scorecard.Application.Audit.Contracts;

/// <summary>What happened to a business record (spec 0004 and 0006, Req 12).</summary>
public enum BusinessEventType
{
    QuoteOpened,
    QuoteDraftEdited,
    QuoteStatusChanged,
    QuoteRevised,
    JobOpened,
}

/// <param name="Detail">Ids, states and numbers only: never a title, a note or an amount (docs/security.md, KVKK).</param>
public sealed record BusinessEvent(BusinessEventType Type, DateTimeOffset OccurredAt, Guid OrganizationId, Guid UserId, string Detail);

/// <summary>The Audit module's public contract for business events (append-only, BR-21).</summary>
public interface IBusinessEventLog
{
    /// <summary>Stages the event in the current unit of work: it is written with the change or not at all.</summary>
    void Add(BusinessEvent businessEvent);
}
