using Scorecard.Application.Audit.Contracts;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.Audit;

/// <summary>Business events in event_log (spec 0004, Req 12), without an IP.</summary>
public sealed class BusinessEventLog(ScorecardDbContext db) : IBusinessEventLog
{
    public void Add(BusinessEvent businessEvent) => db.EventLog.Add(new EventLogRow
    {
        OccurredAt = businessEvent.OccurredAt,
        Type = businessEvent.Type.ToString(),
        OrganizationId = businessEvent.OrganizationId,
        UserId = businessEvent.UserId,
        Detail = businessEvent.Detail,
    });
}
