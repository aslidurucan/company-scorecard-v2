using Scorecard.Application.Jobs.Contracts;
using Scorecard.Domain.Common;

namespace Scorecard.Application.Quotes.Contracts;

/// <summary>A quote was won (BR-6): everything its job starts from.</summary>
/// <param name="Amount">The last revision's: the contract amount.</param>
/// <param name="Plan">Already checked: it adds up to <paramref name="Amount"/>.</param>
public sealed record QuoteWon(
    Guid QuoteId,
    Guid OrganizationId,
    Guid CustomerId,
    Guid OwnerId,
    string Title,
    Money Amount,
    PlannedRevenue Plan,
    Guid WonBy,
    DateTimeOffset WonAt);

/// <summary>
/// Quotes' in-process event (docs/architecture.md, Communication rules). Not a Mediator notification: those skip the
/// permission step and pass silently without a handler (plan 0006, Risks 2). The one who wins a quote requires this
/// handler, so a missing registration fails the request before anything is written.
/// </summary>
public interface IQuoteWonHandler
{
    /// <summary>Stages the job, its revenue lines and its event in the running unit of work; it does not save.</summary>
    Task<JobRef> HandleAsync(QuoteWon won, CancellationToken cancellationToken);
}
