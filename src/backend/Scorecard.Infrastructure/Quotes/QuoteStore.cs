using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Quotes;
using Scorecard.Domain.Quotes;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.Quotes;

/// <summary>
/// Quotes the session sees: the organization filter is the context's, the owner rule is <see cref="Visible"/>.
/// Every state is an open one until quotes can be closed; the spec that adds that filters here.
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

    public Task<int> CountAsync(QuoteAccess access, QuoteFilter filter, CancellationToken cancellationToken) =>
        Matching(access, filter).CountAsync(cancellationToken);

    public async Task<PipelineTotal> TotalAsync(QuoteAccess access, CancellationToken cancellationToken)
    {
        var total = await WithCurrentRevision(Visible(access))
            .GroupBy(_ => 1)
            .Select(rows => new { Amount = rows.Sum(row => row.Revision.AmountValue), Count = rows.Count() })
            .SingleOrDefaultAsync(cancellationToken);
        return total is null ? new PipelineTotal(0m, 0) : new PipelineTotal(total.Amount, total.Count);
    }

    public async Task<IReadOnlyList<Guid>> OwnerIdsAsync(QuoteAccess access, CancellationToken cancellationToken) =>
        await Visible(access).Select(quote => quote.OwnerId).Distinct().ToListAsync(cancellationToken);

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
        var quotes = Visible(access);
        if (filter.Status is { } status)
        {
            quotes = quotes.Where(quote => quote.Status == status);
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
