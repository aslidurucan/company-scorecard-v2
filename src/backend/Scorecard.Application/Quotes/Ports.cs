using Scorecard.Application.Quotes.Contracts;
using Scorecard.Domain.Quotes;

namespace Scorecard.Application.Quotes;

/// <summary>A position in the list, newest first: the quotes after this one.</summary>
public sealed record QuoteCursor(int Year, int Sequence);

/// <summary>A position in the closed quotes, latest closed first; the id tells two closed at the same instant apart.</summary>
public sealed record ClosedQuoteCursor(DateTimeOffset ClosedAt, Guid Id);

/// <param name="Statuses">Open ones only or closed ones only.</param>
/// <param name="ClosedFrom">Closed at or after this instant; for closed states.</param>
/// <param name="ClosedBefore">Closed before this instant; for closed states.</param>
public sealed record QuoteFilter(IReadOnlyList<QuoteStatus> Statuses, Guid? OwnerId, DateTimeOffset? ClosedFrom = null, DateTimeOffset? ClosedBefore = null);

/// <summary>A quote with its last revision.</summary>
public sealed record CurrentQuote(Quote Quote, QuoteRevision Revision);

public sealed record PipelineTotal(decimal Amount, int Count);

/// <summary>
/// Quotes of the session's organization. Every method that returns quotes, or anything about them, takes the
/// session's <see cref="QuoteAccess"/>: forgetting it does not compile.
/// </summary>
public interface IQuoteStore
{
    /// <summary>Tracked, for a change: null when it does not exist or the session does not see it.</summary>
    Task<CurrentQuote?> FindAsync(Guid id, QuoteAccess access, CancellationToken cancellationToken);

    /// <summary>Every revision of the quote, newest first.</summary>
    Task<IReadOnlyList<QuoteRevision>> RevisionsAsync(Guid quoteId, QuoteAccess access, CancellationToken cancellationToken);

    /// <summary>Newest first, by year and sequence.</summary>
    Task<IReadOnlyList<CurrentQuote>> ListAsync(QuoteAccess access, QuoteFilter filter, QuoteCursor? before, int take, CancellationToken cancellationToken);

    /// <summary>Latest closed first, for a filter of closed states.</summary>
    Task<IReadOnlyList<CurrentQuote>> ListClosedAsync(
        QuoteAccess access, QuoteFilter filter, ClosedQuoteCursor? before, int take, CancellationToken cancellationToken);

    Task<int> CountAsync(QuoteAccess access, QuoteFilter filter, CancellationToken cancellationToken);

    /// <summary>The whole open pipeline the session sees, whatever the filter.</summary>
    Task<PipelineTotal> TotalAsync(QuoteAccess access, CancellationToken cancellationToken);

    /// <summary>What the session's quotes closed in [<paramref name="from"/>, <paramref name="before"/>) came to, whatever the filter.</summary>
    Task<QuoteOutcomes> OutcomesAsync(QuoteAccess access, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken);

    Task<bool> AnyAsync(QuoteAccess access, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> OwnerIdsAsync(QuoteAccess access, CancellationToken cancellationToken);

    /// <summary>The numbers of those of <paramref name="ids"/> the session sees; the others are left out.</summary>
    Task<IReadOnlyDictionary<Guid, QuoteReference>> ReferencesAsync(IReadOnlyCollection<Guid> ids, QuoteAccess access, CancellationToken cancellationToken);

    /// <summary>The organization's next number of the year (BR-1); says nothing about any quote, so it takes no access.</summary>
    Task<int> NextSequenceAsync(int year, CancellationToken cancellationToken);

    void Add(Quote quote);

    void Add(QuoteRevision revision);
}
