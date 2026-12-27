using Scorecard.Application.Common;
using Scorecard.Application.Quotes;
using Scorecard.Application.Quotes.Contracts;

namespace Scorecard.Infrastructure.Quotes;

/// <summary>Quotes for other modules, by the same owner rule as everywhere: <see cref="QuoteAccess"/>.</summary>
public sealed class QuoteReferences(ICurrentPrincipal principal, IQuoteStore quotes) : IQuoteReferences
{
    public Task<IReadOnlyDictionary<Guid, QuoteReference>> VisibleAsync(IReadOnlyCollection<Guid> quoteIds, CancellationToken cancellationToken) =>
        quotes.ReferencesAsync(quoteIds, QuoteAccess.For(principal), cancellationToken);
}
