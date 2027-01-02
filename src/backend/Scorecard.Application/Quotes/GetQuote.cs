using Mediator;
using Scorecard.Application.Common;
using Scorecard.Application.Customers.Contracts;
using Scorecard.Application.Identity.Contracts;
using Scorecard.Application.Jobs.Contracts;
using Scorecard.Domain.Identity;
using Scorecard.Domain.Quotes;

namespace Scorecard.Application.Quotes;

/// <summary>One quote with every revision (spec 0004, Req 10). Not seen, missing or malformed: the same not-found.</summary>
[RequiresPermission(Permission.QuotesRead)]
public sealed record GetQuoteQuery(string Id) : IQuery<QuoteDetailDto>, ITargetsRecord
{
    public string? RecordId => Id;
}

/// <param name="Version">Sent back with a change: an older one is refused (Req 11).</param>
/// <param name="Actions">What the session may do now, by role and state: "edit", "send", "revise".</param>
/// <param name="Revisions">Newest first; the first one's amount and validity count.</param>
/// <param name="Outcomes">How the session may close it now: "win", "lose", "abandon" (spec 0006, Req 1 and 2).</param>
/// <param name="ClosedOn">The day it was closed, in the organization's calendar; null while it is open.</param>
/// <param name="LossReason">For a lost quote: FIYAT, RAKIP, ZAMANLAMA or DIGER.</param>
/// <param name="Job">The job a won quote opened.</param>
/// <param name="ThisMonth">"2026-12": the first month a revenue plan may start in, by the server's clock (spec 0006, Req 10).</param>
public sealed record QuoteDetailDto(
    Guid Id,
    string Number,
    string Title,
    Guid CustomerId,
    string Customer,
    Guid OwnerId,
    string Owner,
    string Status,
    int AgeDays,
    bool Expired,
    int Version,
    IReadOnlyList<string> Actions,
    IReadOnlyList<QuoteRevisionDto> Revisions,
    IReadOnlyList<string> Outcomes,
    DateOnly? ClosedOn,
    string? LossReason,
    string? ClosingNote,
    JobRef? Job,
    string ThisMonth);

/// <param name="Date">The day it was added, in the organization's calendar.</param>
public sealed record QuoteRevisionDto(int Number, string Amount, DateOnly ValidUntil, string? Note, DateOnly Date);

public sealed class GetQuoteHandler(
    ICurrentPrincipal principal,
    IQuoteStore quotes,
    ICustomerCatalog customers,
    IOrganizationMembers members,
    IJobDirectory jobs,
    OrganizationCalendar calendar) : IQueryHandler<GetQuoteQuery, QuoteDetailDto>
{
    public async ValueTask<QuoteDetailDto> Handle(GetQuoteQuery query, CancellationToken cancellationToken)
    {
        var access = QuoteAccess.For(principal);
        var (quote, current) = await quotes.RequireAsync(query.Id, access, cancellationToken);
        var revisions = await quotes.RevisionsAsync(quote.Id, access, cancellationToken);
        var titles = await customers.TitlesAsync([quote.CustomerId], cancellationToken);
        var owner = (await members.ListAsync(cancellationToken)).Single(member => member.Id == quote.OwnerId);
        var today = calendar.Today;
        var job = quote.Status == QuoteStatus.Kazanildi
            ? (await jobs.OfQuotesAsync([quote.Id], cancellationToken)).GetValueOrDefault(quote.Id)
            : null;

        return new QuoteDetailDto(
            quote.Id,
            quote.Number,
            quote.Title,
            quote.CustomerId,
            titles[quote.CustomerId],
            quote.OwnerId,
            owner.Label,
            quote.Status.Code(),
            QuoteDays.Age(quote, today),
            QuoteDays.Expired(quote, current, today),
            quote.Version,
            access.CanWrite ? ActionsOf(quote) : [],
            [.. revisions.Select(revision => new QuoteRevisionDto(
                revision.Number,
                revision.Amount.ToApiText(),
                revision.ValidUntil,
                revision.Note,
                OrganizationCalendar.DayOf(revision.CreatedAt)))],
            access.CanWrite ? OutcomesOf(quote) : [],
            QuoteDays.ClosedOn(quote),
            quote.LossReason?.Code(),
            quote.ClosingNote,
            job,
            calendar.ThisMonth.ToString());
    }

    private static IReadOnlyList<string> ActionsOf(Quote quote)
    {
        var actions = new List<string>();
        if (quote.CanEdit)
        {
            actions.Add("edit");
        }

        if (quote.CanSend)
        {
            actions.Add("send");
        }

        if (quote.CanRevise)
        {
            actions.Add("revise");
        }

        return actions;
    }

    private static IReadOnlyList<string> OutcomesOf(Quote quote)
    {
        var outcomes = new List<string>();
        if (quote.CanWin)
        {
            outcomes.Add("win");
        }

        if (quote.CanLose)
        {
            outcomes.Add("lose");
        }

        if (quote.CanAbandon)
        {
            outcomes.Add("abandon");
        }

        return outcomes;
    }
}

public static class QuoteLookup
{
    /// <summary>The quote, or the one not-found answer for a malformed, missing or unseen id (Req 4).</summary>
    public static async Task<CurrentQuote> RequireAsync(this IQuoteStore quotes, string id, QuoteAccess access, CancellationToken cancellationToken) =>
        Guid.TryParse(id, out var quoteId) && await quotes.FindAsync(quoteId, access, cancellationToken) is { } found
            ? found
            : throw new NotFoundException("quote", id);
}
