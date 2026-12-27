namespace Scorecard.Application.Quotes.Contracts;

/// <summary>A quote as other modules see one: its number and last revision.</summary>
public sealed record QuoteReference(string Number, int Revision);

/// <summary>Quotes' public contract (FD-3).</summary>
public interface IQuoteReferences
{
    /// <summary>
    /// Only the quotes the session may see (spec 0004, Req 4): one that is left out must not be shown, nor its owner
    /// (spec 0006, Req 7).
    /// </summary>
    Task<IReadOnlyDictionary<Guid, QuoteReference>> VisibleAsync(IReadOnlyCollection<Guid> quoteIds, CancellationToken cancellationToken);
}
