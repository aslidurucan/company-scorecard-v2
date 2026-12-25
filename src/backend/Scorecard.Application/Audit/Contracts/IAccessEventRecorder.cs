using Scorecard.Domain.Audit;
using Scorecard.Domain.Identity;

namespace Scorecard.Application.Audit.Contracts;

/// <summary>
/// A denied or not-found access (spec 0003, Req 5): ids, role, function and the record id only — never a
/// name, an e-mail or the record's content (docs/security.md, KVKK).
/// </summary>
/// <param name="RecordId">The id as the client sent it; written only when it is a well-formed id.</param>
public sealed record AccessEvent(
    SecurityEventType Type,
    DateTimeOffset OccurredAt,
    string Ip,
    Guid OrganizationId,
    Guid UserId,
    Role Role,
    Permission? Permission,
    string? RecordId);

/// <summary>Writes the event at once, in its own unit of work: the failed request's changes are never saved.</summary>
public interface IAccessEventRecorder
{
    Task RecordAsync(AccessEvent accessEvent, CancellationToken cancellationToken);
}
