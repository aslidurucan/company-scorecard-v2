using System.Globalization;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Application.Customers.Contracts;
using Scorecard.Application.Identity.Contracts;
using Scorecard.Application.Jobs.Contracts;
using Scorecard.Domain.Common;
using Scorecard.Domain.Identity;
using Scorecard.Domain.Quotes;

namespace Scorecard.Application.Quotes;

/// <summary>Teklif Hattı's list (spec 0004, Req 8; spec 0006, Req 8): the open quotes the session sees, or its closed ones, 50 at a time.</summary>
/// <param name="Status">One state, <see cref="ListQuotesHandler.AllClosed"/> for every closed one; empty: every open one.</param>
/// <param name="Period">The quarter a closed quote was closed in, one of <see cref="QuoteListDto.Quarters"/>; empty: any.</param>
/// <param name="Before">The previous page's <see cref="QuoteListDto.Next"/>.</param>
[RequiresPermission(Permission.QuotesRead)]
public sealed record ListQuotesQuery(string? Status, string? Period, string? Owner, string? Before) : IQuery<Result<QuoteListDto>>;

/// <param name="Total">Every open quote the session sees, whatever the filter: "395000.00".</param>
/// <param name="Count">How many quotes <paramref name="Total"/> covers.</param>
/// <param name="Matching">How many match the filter, on all pages.</param>
/// <param name="Next">Pass as <c>before</c> for the next page; null on the last.</param>
/// <param name="HasAny">The session sees some quote, open or closed.</param>
/// <param name="Rate">This quarter's win rate, whatever the filter (spec 0006, Req 9).</param>
/// <param name="Quarters">What <c>period</c> takes: this quarter first, then the seven before it.</param>
public sealed record QuoteListDto(
    string Total,
    int Count,
    int Matching,
    IReadOnlyList<QuoteRowDto> Items,
    string? Next,
    bool HasAny,
    WinRateDto Rate,
    IReadOnlyList<string> Quarters);

/// <param name="AgeDays">Calendar days since it was opened, today = 0 (Req 9).</param>
/// <param name="Expired">It is open and its validity ended before today.</param>
/// <param name="ClosedOn">The day it was closed, in the organization's calendar; null while it is open.</param>
/// <param name="Job">The job a won quote opened.</param>
public sealed record QuoteRowDto(
    Guid Id,
    string Number,
    int Revision,
    string Title,
    string Customer,
    string Amount,
    string Status,
    int AgeDays,
    bool Expired,
    string Owner,
    DateOnly? ClosedOn,
    JobRef? Job);

/// <param name="ByCount">Whole percent; null when nothing was won or lost (BR-5).</param>
public sealed record WinRateDto(int Won, int Lost, int? ByCount, int? ByAmount);

public sealed class ListQuotesHandler(
    ICurrentPrincipal principal,
    IQuoteStore quotes,
    ICustomerCatalog customers,
    IOrganizationMembers members,
    IJobDirectory jobs,
    OrganizationCalendar calendar) : IQueryHandler<ListQuotesQuery, Result<QuoteListDto>>
{
    public const int PageSize = 50;

    /// <summary>The status filter's "Sonuçlananlar".</summary>
    public const string AllClosed = "SONUCLANAN";

    private const int QuarterCount = 8;

    public async ValueTask<Result<QuoteListDto>> Handle(ListQuotesQuery query, CancellationToken cancellationToken)
    {
        var quarters = LastQuarters(calendar.ThisQuarter);
        var errors = new FieldErrors();
        var statuses = ReadStatuses(query.Status, errors);
        var closed = QuoteStatuses.Closed.Contains(statuses[0]);
        var period = ReadPeriod(query.Period, closed, quarters, errors);
        var filter = new QuoteFilter(
            statuses,
            ReadOwner(query.Owner, errors),
            period is { } from ? OrganizationCalendar.StartOf(from) : null,
            period is { } to ? OrganizationCalendar.EndOf(to) : null);
        var before = closed ? null : ReadCursor(query.Before, errors);
        var closedBefore = closed ? ReadClosedCursor(query.Before, errors) : null;
        if (errors.Any)
        {
            return errors.ToError();
        }

        var access = QuoteAccess.For(principal);
        var page = closed
            ? await quotes.ListClosedAsync(access, filter, closedBefore, PageSize + 1, cancellationToken)
            : await quotes.ListAsync(access, filter, before, PageSize + 1, cancellationToken);
        var shown = page.Take(PageSize).ToList();
        var total = await quotes.TotalAsync(access, cancellationToken);
        var matching = await quotes.CountAsync(access, filter, cancellationToken);
        var outcomes = await quotes.OutcomesAsync(
            access, OrganizationCalendar.StartOf(quarters[0]), OrganizationCalendar.EndOf(quarters[0]), cancellationToken);
        var hasAny = total.Count > 0 || shown.Count > 0 || await quotes.AnyAsync(access, cancellationToken);
        var titles = await customers.TitlesAsync([.. shown.Select(row => row.Quote.CustomerId).Distinct()], cancellationToken);
        var names = (await members.ListAsync(cancellationToken)).ToDictionary(member => member.Id, member => member.Label);
        var won = shown.Where(row => row.Quote.Status == QuoteStatus.Kazanildi).Select(row => row.Quote.Id).ToList();
        var opened = won.Count == 0 ? new Dictionary<Guid, JobRef>() : await jobs.OfQuotesAsync(won, cancellationToken);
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
                QuoteDays.Expired(row.Quote, row.Revision, today),
                names[row.Quote.OwnerId],
                QuoteDays.ClosedOn(row.Quote),
                opened.GetValueOrDefault(row.Quote.Id)))],
            page.Count > PageSize ? CursorOf(shown[^1].Quote) : null,
            hasAny,
            RateOf(outcomes),
            [.. quarters.Select(quarter => quarter.Code)]);
    }

    private static WinRateDto RateOf(QuoteOutcomes outcomes)
    {
        var rate = WinRate.Of(outcomes);
        return new WinRateDto(outcomes.Won, outcomes.Lost, rate.ByCount, rate.ByAmount);
    }

    private static List<Quarter> LastQuarters(Quarter current)
    {
        var quarters = new List<Quarter> { current };
        while (quarters.Count < QuarterCount)
        {
            quarters.Add(quarters[^1].Previous());
        }

        return quarters;
    }

    /// <summary>All open or all closed, never mixed; never empty.</summary>
    private static IReadOnlyList<QuoteStatus> ReadStatuses(string? text, FieldErrors errors)
    {
        if (string.IsNullOrEmpty(text))
        {
            return QuoteStatuses.Open;
        }

        if (string.Equals(text, AllClosed, StringComparison.Ordinal))
        {
            return QuoteStatuses.Closed;
        }

        if (QuoteStatuses.TryParse(text, out var status))
        {
            return [status];
        }

        errors.Add("status", FieldReason.Invalid);
        return QuoteStatuses.Open;
    }

    /// <summary>Only one of the quarters offered: any other text, or a period for open quotes, is refused.</summary>
    private static Quarter? ReadPeriod(string? text, bool closed, List<Quarter> quarters, FieldErrors errors)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        var index = closed ? quarters.FindIndex(quarter => string.Equals(quarter.Code, text, StringComparison.Ordinal)) : -1;
        if (index >= 0)
        {
            return quarters[index];
        }

        errors.Add("period", FieldReason.Invalid);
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

    private static string CursorOf(Quote quote) => quote.ClosedAt is { } closedAt
        ? string.Create(CultureInfo.InvariantCulture, $"{closedAt.UtcTicks}-{quote.Id:N}")
        : string.Create(CultureInfo.InvariantCulture, $"{quote.Year}-{quote.Sequence}");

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

    private static ClosedQuoteCursor? ReadClosedCursor(string? text, FieldErrors errors)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        var parts = text.Split('-');
        if (parts.Length == 2
            && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            && ticks <= DateTimeOffset.MaxValue.Ticks
            && Guid.TryParseExact(parts[1], "N", out var id))
        {
            return new ClosedQuoteCursor(new DateTimeOffset(ticks, TimeSpan.Zero), id);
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

    /// <summary>A closed quote no longer expires (spec 0006, Req 8).</summary>
    public static bool Expired(Quote quote, QuoteRevision revision, DateOnly today) => !quote.IsClosed && Expired(revision, today);

    public static DateOnly? ClosedOn(Quote quote) => quote.ClosedAt is { } closedAt ? OrganizationCalendar.DayOf(closedAt) : null;
}
