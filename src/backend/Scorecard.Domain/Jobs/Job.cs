using System.Globalization;
using Scorecard.Domain.Common;

namespace Scorecard.Domain.Jobs;

/// <summary>What a won quote hands to its job (BR-6).</summary>
public sealed record WonContract(Guid OrganizationId, Guid QuoteId, Guid CustomerId, Guid OwnerId, string Title, Money Amount);

/// <summary>A contract, <c>İŞ-NNN</c> (spec 0006, Req 6). A quote opens at most one.</summary>
public sealed class Job : ITenantOwned
{
    private Job()
    {
    }

    public Guid Id { get; private set; }

    public Guid OrganizationId { get; private set; }

    /// <summary>From 1 per organization; a new year does not start it again.</summary>
    public int Sequence { get; private set; }

    public Guid QuoteId { get; private set; }

    public Guid CustomerId { get; private set; }

    public Guid OwnerId { get; private set; }

    public string Title { get; private set; } = string.Empty;

    /// <summary>The stored number; <see cref="ContractAmount"/> is the same with its currency.</summary>
    public decimal ContractAmountValue { get; private set; }

    public Money ContractAmount => Money.Lira(ContractAmountValue);

    public Distribution Distribution { get; private set; }

    public JobStatus Status { get; private set; }

    public DateTimeOffset OpenedAt { get; private set; }

    /// <summary>Three digits, four after 999.</summary>
    public string Number => NumberOf(Sequence);

    public static string NumberOf(int sequence) => string.Create(CultureInfo.InvariantCulture, $"İŞ-{sequence:000}");

    /// <summary>
    /// The job with its revenue lines. Lines that do not add up to the contract (BR-9) are a programming error here:
    /// the plan is refused before the quote is won.
    /// </summary>
    public static (Job Job, IReadOnlyList<RevenueLine> Lines) Open(
        WonContract contract, int sequence, Distribution distribution, IReadOnlyList<PlanLine> plan, DateTimeOffset now)
    {
        if (plan.Count == 0 || plan.Any(line => line.Amount < AmountText.Minimum) || plan.Sum(line => line.Amount) != contract.Amount.Amount)
        {
            throw new InvalidOperationException("A job's revenue lines must add up to its contract amount (BR-9).");
        }

        var job = new Job
        {
            Id = Guid.CreateVersion7(),
            OrganizationId = contract.OrganizationId,
            Sequence = sequence,
            QuoteId = contract.QuoteId,
            CustomerId = contract.CustomerId,
            OwnerId = contract.OwnerId,
            Title = contract.Title,
            ContractAmountValue = contract.Amount.Amount,
            Distribution = distribution,
            Status = JobStatus.Aktif,
            OpenedAt = now,
        };
        return (job, [.. plan.Select(line => RevenueLine.For(job, line))]);
    }
}
