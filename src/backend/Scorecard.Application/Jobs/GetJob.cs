using Mediator;
using Scorecard.Application.Common;
using Scorecard.Application.Customers.Contracts;
using Scorecard.Application.Identity.Contracts;
using Scorecard.Application.Quotes.Contracts;
using Scorecard.Domain.Common;
using Scorecard.Domain.Identity;
using Scorecard.Domain.Jobs;

namespace Scorecard.Application.Jobs;

/// <summary>One job with its revenue plan (spec 0006, Req 7). Another organization's, missing or malformed: the same not-found.</summary>
[RequiresPermission(Permission.JobsRead)]
public sealed record GetJobQuery(string Id) : IQuery<JobDetailDto>, ITargetsRecord
{
    public string? RecordId => Id;
}

/// <param name="OpenedOn">In the organization's calendar.</param>
/// <param name="Total">The lines' sum.</param>
/// <param name="Owner">Null, like <paramref name="Quote"/>, when the session may not see the quote (Req 7).</param>
public sealed record JobDetailDto(
    Guid Id,
    string Number,
    string Title,
    string Customer,
    string ContractAmount,
    string Distribution,
    string Status,
    DateOnly OpenedOn,
    IReadOnlyList<RevenueLineDto> Lines,
    string Total,
    string? Owner,
    SourceQuoteDto? Quote);

/// <param name="Period">"2026-12".</param>
public sealed record RevenueLineDto(string Period, string Amount, string Status);

public sealed record SourceQuoteDto(Guid Id, string Number, int Revision);

public sealed class GetJobHandler(IJobStore jobs, ICustomerCatalog customers, IOrganizationMembers members, IQuoteReferences quotes)
    : IQueryHandler<GetJobQuery, JobDetailDto>
{
    public async ValueTask<JobDetailDto> Handle(GetJobQuery query, CancellationToken cancellationToken)
    {
        var job = Guid.TryParse(query.Id, out var id) ? await jobs.FindAsync(id, cancellationToken) : null;
        if (job is null)
        {
            throw new NotFoundException("job", query.Id);
        }

        var lines = await jobs.LinesAsync(job.Id, cancellationToken);
        var titles = await customers.TitlesAsync([job.CustomerId], cancellationToken);
        var visible = await quotes.VisibleAsync([job.QuoteId], cancellationToken);
        var quote = visible.GetValueOrDefault(job.QuoteId);
        var owner = quote is null ? null : (await members.ListAsync(cancellationToken)).Single(member => member.Id == job.OwnerId).Label;

        return new JobDetailDto(
            job.Id,
            job.Number,
            job.Title,
            titles[job.CustomerId],
            job.ContractAmount.ToApiText(),
            job.Distribution.Code(),
            job.Status.Code(),
            OrganizationCalendar.DayOf(job.OpenedAt),
            [.. lines.Select(line => new RevenueLineDto(line.Period.ToString(), line.Amount.ToApiText(), line.Status.Code()))],
            Money.Lira(lines.Sum(line => line.AmountValue)).ToApiText(),
            owner,
            quote is null ? null : new SourceQuoteDto(job.QuoteId, quote.Number, quote.Revision));
    }
}
