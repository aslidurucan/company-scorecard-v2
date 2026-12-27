using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Quotes;
using Scorecard.Application.Quotes.Contracts;
using Scorecard.Domain.Quotes;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.Quotes;

/// <summary>
/// Quotes the session sees: the organization filter is the context's, the owner rule is <see cref="Visible"/>.
/// The open pipeline is the three open states: closed quotes appear only where they are asked for (spec 0006, Req 8).
/// </summary>
public sealed class QuoteStore(ScorecardDbContext db) : IQuoteStore
{
    public async Task<CurrentQuote?> FindAsync(Guid id, QuoteAccess access, CancellationToken cancellationToken)
    {
        var quote = await Visible(access).SingleOrDefaultAsync(q => q.Id == id, cancellationToken);
        if (quote is null)
        {
            return null;
        }

        var revision = await db.QuoteRevisions.SingleAsync(r => r.QuoteId == id && r.Number == quote.CurrentRevision, cancellationToken);
        return new CurrentQuote(quote, revision);
    }

    public async Task<IReadOnlyList<QuoteRevision>> RevisionsAsync(Guid quoteId, QuoteAccess access, CancellationToken cancellationToken) =>
        await (from revision in db.QuoteRevisions.AsNoTracking()
               join quote in Visible(access) on revision.QuoteId equals quote.Id
               where quote.Id == quoteId
               orderby revision.Number descending
               select revision).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<CurrentQuote>> ListAsync(
        QuoteAccess access, QuoteFilter filter, QuoteCursor? before, int take, CancellationToken cancellationToken)
    {
        var quotes = Matching(access, filter);
        if (before is not null)
        {
            quotes = quotes.Where(q => q.Year < before.Year || (q.Year == before.Year && q.Sequence < before.Sequence));
        }

        var rows = await WithCurrentRevision(quotes)
            .OrderByDescending(row => row.Quote.Year)
            .ThenByDescending(row => row.Quote.Sequence)
            .Take(take)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        return [.. rows.Select(row => new CurrentQuote(row.Quote, row.Revision))];
    }

    public async Task<IReadOnlyList<CurrentQuote>> ListClosedAsync(
        QuoteAccess access, QuoteFilter filter, ClosedQuoteCursor? before, int take, CancellationToken cancellationToken)
    {
        var quotes = Matching(access, filter);
        if (before is not null)
        {
            var (closedAt, id) = (before.ClosedAt, before.Id);
            quotes = quotes.Where(q => q.ClosedAt < closedAt || (q.ClosedAt == closedAt && q.Id.CompareTo(id) < 0));
        }

        var rows = await WithCurrentRevision(quotes)
            .OrderByDescending(row => row.Quote.ClosedAt)
            .ThenByDescending(row => row.Quote.Id)
            .Take(take)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        return [.. rows.Select(row => new CurrentQuote(row.Quote, row.Revision))];
    }

    public Task<int> CountAsync(QuoteAccess access, QuoteFilter filter, CancellationToken cancellationToken) =>
        Matching(access, filter).CountAsync(cancellationToken);

    public async Task<PipelineTotal> TotalAsync(QuoteAccess access, CancellationToken cancellationToken)
    {
        var total = await WithCurrentRevision(Matching(access, new QuoteFilter(QuoteStatuses.Open, null)))
            .GroupBy(_ => 1)
            .Select(rows => new { Amount = rows.Sum(row => row.Revision.AmountValue), Count = rows.Count() })
            .SingleOrDefaultAsync(cancellationToken);
        return total is null ? new PipelineTotal(0m, 0) : new PipelineTotal(total.Amount, total.Count);
    }

    public async Task<QuoteOutcomes> OutcomesAsync(
        QuoteAccess access, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken)
    {
        var filter = new QuoteFilter([QuoteStatus.Kazanildi, QuoteStatus.Kaybedildi], null, from, before); // BR-5: abandoned ones are not in it
        var sums = await WithCurrentRevision(Matching(access, filter))
            .GroupBy(row => row.Quote.Status)
            .Select(rows => new { Status = rows.Key, Amount = rows.Sum(row => row.Revision.AmountValue), Count = rows.Count() })
            .ToListAsync(cancellationToken);
        var won = sums.SingleOrDefault(sum => sum.Status == QuoteStatus.Kazanildi);
        var lost = sums.SingleOrDefault(sum => sum.Status == QuoteStatus.Kaybedildi);
        return new QuoteOutcomes(won?.Count ?? 0, won?.Amount ?? 0m, lost?.Count ?? 0, lost?.Amount ?? 0m);
    }

    public Task<bool> AnyAsync(QuoteAccess access, CancellationToken cancellationToken) => Visible(access).AnyAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> OwnerIdsAsync(QuoteAccess access, CancellationToken cancellationToken) =>
        await Visible(access).Select(quote => quote.OwnerId).Distinct().ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, QuoteReference>> ReferencesAsync(
        IReadOnlyCollection<Guid> ids, QuoteAccess access, CancellationToken cancellationToken)
    {
        var quotes = await Visible(access).AsNoTracking()
            .Where(quote => ids.Contains(quote.Id))
            .Select(quote => new { quote.Id, quote.Year, quote.Sequence, quote.CurrentRevision })
            .ToListAsync(cancellationToken);
        return quotes.ToDictionary(quote => quote.Id, quote => new QuoteReference(Quote.NumberOf(quote.Year, quote.Sequence), quote.CurrentRevision));
    }

    public async Task<int> NextSequenceAsync(int year, CancellationToken cancellationToken) =>
        (await db.Quotes.Where(quote => quote.Year == year).MaxAsync(quote => (int?)quote.Sequence, cancellationToken) ?? 0) + 1;

    public void Add(Quote quote) => db.Quotes.Add(quote);

    public void Add(QuoteRevision revision) => db.QuoteRevisions.Add(revision);

    /// <summary>The owner rule (spec 0004, Req 4), in one place.</summary>
    private IQueryable<Quote> Visible(QuoteAccess access)
    {
        var userId = access.UserId;
        return access.SeesAll ? db.Quotes : db.Quotes.Where(quote => quote.OwnerId == userId);
    }

    private IQueryable<Quote> Matching(QuoteAccess access, QuoteFilter filter)
    {
        var statuses = filter.Statuses;
        var quotes = Visible(access).Where(quote => statuses.Contains(quote.Status));
        if (filter.ClosedFrom is { } from)
        {
            quotes = quotes.Where(quote => quote.ClosedAt >= from);
        }

        if (filter.ClosedBefore is { } before)
        {
            quotes = quotes.Where(quote => quote.ClosedAt < before);
        }

        if (filter.OwnerId is { } owner)
        {
            quotes = quotes.Where(quote => quote.OwnerId == owner);
        }

        return quotes;
    }

    private IQueryable<Row> WithCurrentRevision(IQueryable<Quote> quotes) =>
        from quote in quotes
        join revision in db.QuoteRevisions
            on new { Id = quote.Id, Number = quote.CurrentRevision } equals new { Id = revision.QuoteId, revision.Number }
        select new Row { Quote = quote, Revision = revision };

    private sealed class Row
    {
        public required Quote Quote { get; init; }

        public required QuoteRevision Revision { get; init; }
    }
}
