using System.Globalization;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Application.Customers.Contracts;
using Scorecard.Application.Identity.Contracts;
using Scorecard.Domain.Common;
using Scorecard.Domain.Identity;
using Scorecard.Domain.Quotes;

namespace Scorecard.Application.Quotes;

/// <summary>Teklif Hattı's list (spec 0004, Req 8): the open quotes the session sees, 50 at a time.</summary>
/// <param name="Before">The previous page's <see cref="QuoteListDto.Next"/>.</param>
[RequiresPermission(Permission.QuotesRead)]
public sealed record ListQuotesQuery(string? Status, string? Owner, string? Before) : IQuery<Result<QuoteListDto>>;

/// <param name="Total">Every open quote the session sees, whatever the filter: "395000.00".</param>
/// <param name="Count">How many quotes <paramref name="Total"/> covers.</param>
/// <param name="Matching">How many match the filter, on all pages.</param>
/// <param name="Next">Pass as <c>before</c> for the next page; null on the last.</param>
public sealed record QuoteListDto(string Total, int Count, int Matching, IReadOnlyList<QuoteRowDto> Items, string? Next);

/// <param name="AgeDays">Calendar days since it was opened, today = 0 (Req 9).</param>
/// <param name="Expired">Its validity ended before today.</param>
public sealed record QuoteRowDto(
    Guid Id, string Number, int Revision, string Title, string Customer, string Amount, string Status, int AgeDays, bool Expired, string Owner);

public sealed class ListQuotesHandler(
    ICurrentPrincipal principal,
    IQuoteStore quotes,
    ICustomerCatalog customers,
    IOrganizationMembers members,
    OrganizationCalendar calendar) : IQueryHandler<ListQuotesQuery, Result<QuoteListDto>>
{
    public const int PageSize = 50;

    public async ValueTask<Result<QuoteListDto>> Handle(ListQuotesQuery query, CancellationToken cancellationToken)
    {
        var errors = new FieldErrors();
        var filter = new QuoteFilter(ReadStatus(query.Status, errors), ReadOwner(query.Owner, errors));
        var before = ReadCursor(query.Before, errors);
        if (errors.Any)
        {
            return errors.ToError();
        }

        var access = QuoteAccess.For(principal);
        var page = await quotes.ListAsync(access, filter, before, PageSize + 1, cancellationToken);
        var shown = page.Take(PageSize).ToList();
        var total = await quotes.TotalAsync(access, cancellationToken);
        var matching = await quotes.CountAsync(access, filter, cancellationToken);
        var titles = await customers.TitlesAsync([.. shown.Select(row => row.Quote.CustomerId).Distinct()], cancellationToken);
        var names = (await members.ListAsync(cancellationToken)).ToDictionary(member => member.Id, member => member.Name);
        var today = calendar.Today;

        return new QuoteListDto(
            Money.Lira(total.Amount).ToApiText(),
            total.Count,
            matching,
            [.. shown.Select(row => new QuoteRowDto(
                row.Quote.Id,
                row.Quote.Number,
                row.Quote.CurrentRevision,
                row.Quote.Title,
                titles[row.Quote.CustomerId],
                row.Revision.Amount.ToApiText(),
                row.Quote.Status.Code(),
                QuoteDays.Age(row.Quote, today),
                QuoteDays.Expired(row.Revision, today),
                names[row.Quote.OwnerId]))],
            page.Count > PageSize ? CursorOf(shown[^1].Quote) : null);
    }

    private static QuoteStatus? ReadStatus(string? text, FieldErrors errors)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        if (QuoteStatuses.TryParse(text, out var status))
        {
            return status;
        }

        errors.Add("status", FieldReason.Invalid);
        return null;
    }

    private static Guid? ReadOwner(string? text, FieldErrors errors)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        if (Guid.TryParse(text, out var owner))
        {
            return owner;
        }

        errors.Add(QuoteFields.Owner, FieldReason.Invalid);
        return null;
    }

    private static string CursorOf(Quote quote) => string.Create(CultureInfo.InvariantCulture, $"{quote.Year}-{quote.Sequence}");

    private static QuoteCursor? ReadCursor(string? text, FieldErrors errors)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        var parts = text.Split('-');
        if (parts.Length == 2
            && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var year)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var sequence))
        {
            return new QuoteCursor(year, sequence);
        }

        errors.Add("before", FieldReason.Invalid);
        return null;
    }
}

/// <summary>Req 9: age and expiry in the organization's calendar; neither is stored.</summary>
public static class QuoteDays
{
    public static int Age(Quote quote, DateOnly today) => today.DayNumber - OrganizationCalendar.DayOf(quote.OpenedAt).DayNumber;

    public static bool Expired(QuoteRevision revision, DateOnly today) => revision.ValidUntil < today;
}
