using Mediator;
using Scorecard.Application.Audit.Contracts;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Identity;

namespace Scorecard.Application.Quotes;

/// <summary>"Vazgeçildi olarak kapat" (spec 0006, Req 3): stays out of the win rate (BR-5).</summary>
[RequiresPermission(Permission.QuotesWrite)]
public sealed record AbandonQuoteCommand(string Id, int? Version, string? Note) : ICommand<Result<QuoteSavedDto>>, ITargetsRecord
{
    public string? RecordId => Id;
}

/// <summary>Answers in the order of <see cref="EditDraftHandler"/>.</summary>
public sealed class AbandonQuoteHandler(
    ICurrentPrincipal principal,
    IUnitOfWork unitOfWork,
    IQuoteStore quotes,
    IBusinessEventLog events,
    OrganizationCalendar calendar) : ICommandHandler<AbandonQuoteCommand, Result<QuoteSavedDto>>
{
    public async ValueTask<Result<QuoteSavedDto>> Handle(AbandonQuoteCommand command, CancellationToken cancellationToken) =>
        await unitOfWork.ExecuteWithRetryAsync<QuoteSavedDto>(async ct =>
        {
            var (quote, _) = await quotes.RequireAsync(command.Id, QuoteAccess.For(principal), ct);
            if (quote.Version != command.Version)
            {
                return Error.Conflict;
            }

            var now = calendar.Now;
            var from = quote.Status;
            if (quote.Abandon(command.Note, now).Error is { } refused)
            {
                return refused;
            }

            events.Add(QuoteEvents.StatusChanged(principal, quote, from, now));
            return new QuoteSavedDto(quote.Id, quote.Number, quote.Version);
        }, cancellationToken);
}
