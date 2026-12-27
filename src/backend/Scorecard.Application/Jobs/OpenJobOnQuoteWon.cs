using Scorecard.Application.Audit.Contracts;
using Scorecard.Application.Jobs.Contracts;
using Scorecard.Application.Quotes.Contracts;
using Scorecard.Domain.Jobs;

namespace Scorecard.Application.Jobs;

/// <summary>BR-6: the won quote's job, with its revenue lines, in the same transaction.</summary>
public sealed class OpenJobOnQuoteWon(IJobStore jobs, IBusinessEventLog events) : IQuoteWonHandler
{
    public async Task<JobRef> HandleAsync(QuoteWon won, CancellationToken cancellationToken)
    {
        if (!JobCodes.TryParse(won.Plan.Distribution, out Distribution distribution))
        {
            throw new InvalidOperationException("Unknown distribution in a checked plan.");
        }

        var sequence = await jobs.NextSequenceAsync(cancellationToken);
        var (job, lines) = Job.Open(
            new WonContract(won.OrganizationId, won.QuoteId, won.CustomerId, won.OwnerId, won.Title, won.Amount),
            sequence,
            distribution,
            [.. won.Plan.Lines.Select(line => new PlanLine(line.Period, line.Amount))],
            won.WonAt);
        jobs.Add(job, lines);
        events.Add(new BusinessEvent(
            BusinessEventType.JobOpened, won.WonAt, won.OrganizationId, won.WonBy, $"job={job.Id};quote={won.QuoteId}"));
        return new JobRef(job.Id, job.Number);
    }
}
