using Scorecard.Application.Audit.Contracts;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.Audit;

/// <summary>An event_log row: append-only (BR-21); ids, IP, type and time only (docs/security.md, KVKK).</summary>
public sealed class EventLogRow
{
    public long Id { get; set; }

    public DateTimeOffset OccurredAt { get; set; }

    public string Type { get; set; } = string.Empty;

    public Guid? OrganizationId { get; set; }

    public Guid? UserId { get; set; }

    public string Ip { get; set; } = string.Empty;

    public string? Detail { get; set; }
}

public sealed class SecurityEventLog(ScorecardDbContext db) : ISecurityEventLog
{
    public void Add(SecurityEvent securityEvent) => db.EventLog.Add(new EventLogRow
    {
        OccurredAt = securityEvent.OccurredAt,
        Type = securityEvent.Type.ToString(),
        OrganizationId = securityEvent.OrganizationId,
        UserId = securityEvent.UserId,
        Ip = securityEvent.Ip,
        Detail = securityEvent.Detail,
    });
}
