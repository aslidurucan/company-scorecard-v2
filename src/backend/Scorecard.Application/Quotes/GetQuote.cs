using Mediator;
using Scorecard.Application.Common;
using Scorecard.Application.Customers.Contracts;
using Scorecard.Application.Identity.Contracts;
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
    IReadOnlyList<QuoteRevisionDto> Revisions);

/// <param name="Date">The day it was added, in the organization's calendar.</param>
public sealed record QuoteRevisionDto(int Number, string Amount, DateOnly ValidUntil, string? Note, DateOnly Date);

public sealed class GetQuoteHandler(
    ICurrentPrincipal principal,
    IQuoteStore quotes,
    ICustomerCatalog customers,
    IOrganizationMembers members,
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

        return new QuoteDetailDto(
            quote.Id,
            quote.Number,
            quote.Title,
            quote.CustomerId,
            titles[quote.CustomerId],
            quote.OwnerId,
            owner.Name,
            quote.Status.Code(),
            QuoteDays.Age(quote, today),
            QuoteDays.Expired(current, today),
            quote.Version,
            access.CanWrite ? ActionsOf(quote) : [],
            [.. revisions.Select(revision => new QuoteRevisionDto(
                revision.Number,
                revision.Amount.ToApiText(),
                revision.ValidUntil,
                revision.Note,
                OrganizationCalendar.DayOf(revision.CreatedAt)))]);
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
}

public static class QuoteLookup
{
    /// <summary>The quote, or the one not-found answer for a malformed, missing or unseen id (Req 4).</summary>
    public static async Task<CurrentQuote> RequireAsync(this IQuoteStore quotes, string id, QuoteAccess access, CancellationToken cancellationToken) =>
        Guid.TryParse(id, out var quoteId) && await quotes.FindAsync(quoteId, access, cancellationToken) is { } found
            ? found
            : throw new NotFoundException("quote", id);
}
