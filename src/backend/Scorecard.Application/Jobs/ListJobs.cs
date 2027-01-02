using System.Globalization;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Application.Customers.Contracts;
using Scorecard.Application.Identity.Contracts;
using Scorecard.Application.Quotes.Contracts;
using Scorecard.Domain.Common;
using Scorecard.Domain.Identity;
using Scorecard.Domain.Jobs;

namespace Scorecard.Application.Jobs;

/// <summary>İşler ve Gelir's list (spec 0006, Req 7): the organization's jobs, newest first, 50 at a time.</summary>
/// <param name="Before">The previous page's <see cref="JobListDto.Next"/>.</param>
[RequiresPermission(Permission.JobsRead)]
public sealed record ListJobsQuery(string? Before) : IQuery<Result<JobListDto>>;

/// <param name="Count">Every job, on all pages.</param>
/// <param name="Next">Pass as <c>before</c> for the next page; null on the last.</param>
public sealed record JobListDto(int Count, IReadOnlyList<JobRowDto> Items, string? Next);

/// <param name="LineCount">How many months the contract amount is spread over.</param>
/// <param name="Owner">Null when the session may not see the job's quote: the owner would give it away (Req 7).</param>
public sealed record JobRowDto(
    Guid Id, string Number, string Title, string Customer, string ContractAmount, string Distribution, int LineCount, string Status, string? Owner);

public sealed class ListJobsHandler(IJobStore jobs, ICustomerCatalog customers, IOrganizationMembers members, IQuoteReferences quotes)
    : IQueryHandler<ListJobsQuery, Result<JobListDto>>
{
    public const int PageSize = 50;

    public async ValueTask<Result<JobListDto>> Handle(ListJobsQuery query, CancellationToken cancellationToken)
    {
        int? before = null;
        if (!string.IsNullOrEmpty(query.Before))
        {
            if (!int.TryParse(query.Before, NumberStyles.None, CultureInfo.InvariantCulture, out var sequence))
            {
                var errors = new FieldErrors();
                errors.Add("before", FieldReason.Invalid);
                return errors.ToError();
            }

            before = sequence;
        }

        var page = await jobs.ListAsync(before, PageSize + 1, cancellationToken);
        var shown = page.Take(PageSize).ToList();
        var titles = await customers.TitlesAsync([.. shown.Select(row => row.Job.CustomerId).Distinct()], cancellationToken);
        var visible = await quotes.VisibleAsync([.. shown.Select(row => row.Job.QuoteId)], cancellationToken);
        var names = (await members.ListAsync(cancellationToken)).ToDictionary(member => member.Id, member => member.Label);

        return new JobListDto(
            await jobs.CountAsync(cancellationToken),
            [.. shown.Select(row => new JobRowDto(
                row.Job.Id,
                row.Job.Number,
                row.Job.Title,
                titles[row.Job.CustomerId],
                row.Job.ContractAmount.ToApiText(),
                row.Job.Distribution.Code(),
                row.LineCount,
                row.Job.Status.Code(),
                visible.ContainsKey(row.Job.QuoteId) ? names[row.Job.OwnerId] : null))],
            page.Count > PageSize ? shown[^1].Job.Sequence.ToString(CultureInfo.InvariantCulture) : null);
    }
}
