using Microsoft.Extensions.DependencyInjection;
using Scorecard.Application.Audit.Contracts;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.Audit;

/// <summary>
/// Writes an access event at once in a fresh DI scope (plan 0003): the failed request's own DbContext may hold
/// changes that must never be saved. A failure surfaces to the caller, which answers 503 (fail closed).
/// </summary>
public sealed class AccessEventRecorder(IServiceScopeFactory scopes) : IAccessEventRecorder
{
    public async Task RecordAsync(AccessEvent accessEvent, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ScorecardDbContext>();
        db.EventLog.Add(new EventLogRow
        {
            OccurredAt = accessEvent.OccurredAt,
            Type = accessEvent.Type.ToString(),
            OrganizationId = accessEvent.OrganizationId,
            UserId = accessEvent.UserId,
            Ip = accessEvent.Ip,
            Detail = Detail(accessEvent),
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// <c>function=&lt;permission&gt; role=&lt;code&gt; record=&lt;guid|invalid|-&gt;</c>. A malformed id is never
    /// written as sent — free text in a URL may be personal data (plan 0003, Risks).
    /// </summary>
    public static string Detail(AccessEvent accessEvent)
    {
        var function = accessEvent.Permission is { } permission ? Domain.Identity.Permissions.Code(permission) : "-";
        var record = accessEvent.RecordId switch
        {
            null => "-",
            var id when Guid.TryParse(id, out var guid) => guid.ToString("D"),
            _ => "invalid",
        };
        return $"function={function} role={Domain.Identity.Roles.Code(accessEvent.Role)} record={record}";
    }
}
