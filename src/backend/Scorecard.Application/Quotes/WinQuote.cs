using Mediator;
using Scorecard.Application.Audit.Contracts;
using Scorecard.Application.Common;
using Scorecard.Application.Jobs.Contracts;
using Scorecard.Application.Quotes.Contracts;
using Scorecard.Domain.Common;
using Scorecard.Domain.Identity;

namespace Scorecard.Application.Quotes;

/// <summary>"Kazanıldı olarak kapat ve işi aç" (spec 0006, Req 4; BR-6).</summary>
[RequiresPermission(Permission.QuotesWrite)]
public sealed record WinQuoteCommand(string Id, int? Version, PlanInput Plan) : ICommand<Result<QuoteWonDto>>, ITargetsRecord
{
    public string? RecordId => Id;
}

/// <param name="Job">The job just opened.</param>
public sealed record QuoteWonDto(Guid Id, string Number, int Version, JobRef Job);

/// <summary>
/// Answers in the order of <see cref="EditDraftHandler"/>. The quote, its job, the revenue lines and both events are
/// one transaction. The quote's row is written first: of two requests at once the second one meets a new version there
/// and never reaches the job.
/// </summary>
public sealed class WinQuoteHandler(
    ICurrentPrincipal principal,
    IUnitOfWork unitOfWork,
    IQuoteStore quotes,
    IRevenuePlanner planner,
    IQuoteWonHandler quoteWon,
    IBusinessEventLog events,
    OrganizationCalendar calendar) : ICommandHandler<WinQuoteCommand, Result<QuoteWonDto>>
{
    public async ValueTask<Result<QuoteWonDto>> Handle(WinQuoteCommand command, CancellationToken cancellationToken) =>
        await unitOfWork.ExecuteWithRetryAsync<QuoteWonDto>(async ct =>
        {
            var (quote, revision) = await quotes.RequireAsync(command.Id, QuoteAccess.For(principal), ct);
            if (quote.Version != command.Version)
            {
                return Error.Conflict;
            }

            if (!quote.CanWin)
            {
                return Error.InvalidState;
            }

            var plan = planner.PlanToSave(command.Plan, revision.Amount);
            if (!plan.IsSuccess)
            {
                return plan.Error!;
            }

            var now = calendar.Now;
            var from = quote.Status;
            if (quote.Win(now).Error is { } refused)
            {
                return refused;
            }

            events.Add(QuoteEvents.StatusChanged(principal, quote, from, now));
            await unitOfWork.SaveAsync(ct);
            var job = await quoteWon.HandleAsync(
                new QuoteWon(
                    quote.Id, quote.OrganizationId, quote.CustomerId, quote.OwnerId, quote.Title, revision.Amount, plan.Value, principal.UserId, now),
                ct);
            return new QuoteWonDto(quote.Id, quote.Number, quote.Version, job);
        }, cancellationToken);
}
