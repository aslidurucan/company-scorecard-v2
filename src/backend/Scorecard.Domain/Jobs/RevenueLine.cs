using Scorecard.Domain.Common;

namespace Scorecard.Domain.Jobs;

/// <summary>A job's planned amount in one month (BR-9, BR-11).</summary>
public sealed class RevenueLine : ITenantOwned
{
    private RevenueLine()
    {
    }

    public Guid Id { get; private set; }

    public Guid OrganizationId { get; private set; }

    public Guid JobId { get; private set; }

    public Period Period { get; private set; }

    /// <summary>The stored number; <see cref="Amount"/> is the same with its currency.</summary>
    public decimal AmountValue { get; private set; }

    public Money Amount => Money.Lira(AmountValue);

    public RevenueLineStatus Status { get; private set; }

    internal static RevenueLine For(Job job, PlanLine line) => new()
    {
        Id = Guid.CreateVersion7(),
        OrganizationId = job.OrganizationId,
        JobId = job.Id,
        Period = line.Period,
        AmountValue = line.Amount,
        Status = RevenueLineStatus.Bekliyor,
    };
}
