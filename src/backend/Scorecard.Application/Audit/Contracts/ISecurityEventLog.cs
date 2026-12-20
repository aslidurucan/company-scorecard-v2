using Scorecard.Domain.Audit;

namespace Scorecard.Application.Audit.Contracts;

/// <summary>
/// A sign-in or session event (spec 0002, Req 10). Ids only: never an e-mail, a name or anything derived
/// from them (docs/security.md, KVKK); organization and user stay null when unknown.
/// </summary>
public sealed record SecurityEvent(
    SecurityEventType Type,
    DateTimeOffset OccurredAt,
    string Ip,
    Guid? OrganizationId = null,
    Guid? UserId = null,
    string? Detail = null);

/// <summary>The Audit module's public contract for security events (append-only, BR-21).</summary>
public interface ISecurityEventLog
{
    /// <summary>Stages the event in the current unit of work; it is written when that commits.</summary>
    void Add(SecurityEvent securityEvent);
}
