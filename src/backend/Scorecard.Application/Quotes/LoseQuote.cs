using Mediator;
using Scorecard.Application.Audit.Contracts;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Identity;

namespace Scorecard.Application.Quotes;

/// <summary>"Kaybedildi olarak kapat" (spec 0006, Req 3; BR-4): never without a reason.</summary>
[RequiresPermission(Permission.QuotesWrite)]
public sealed record LoseQuoteCommand(string Id, int? Version, string? Reason, string? Note) : ICommand<Result<QuoteSavedDto>>, ITargetsRecord
{
    public string? RecordId => Id;
}

/// <summary>Answers in the order of <see cref="EditDraftHandler"/>.</summary>
public sealed class LoseQuoteHandler(
    ICurrentPrincipal principal,
    IUnitOfWork unitOfWork,
    IQuoteStore quotes,
    IBusinessEventLog events,
    OrganizationCalendar calendar) : ICommandHandler<LoseQuoteCommand, Result<QuoteSavedDto>>
{
    public async ValueTask<Result<QuoteSavedDto>> Handle(LoseQuoteCommand command, CancellationToken cancellationToken) =>
        await unitOfWork.ExecuteWithRetryAsync<QuoteSavedDto>(async ct =>
        {
            var (quote, _) = await quotes.RequireAsync(command.Id, QuoteAccess.For(principal), ct);
            if (quote.Version != command.Version)
            {
                return Error.Conflict;
            }

            var now = calendar.Now;
            var from = quote.Status;
            if (quote.Lose(command.Reason, command.Note, now).Error is { } refused)
            {
                return refused;
            }

            events.Add(QuoteEvents.StatusChanged(principal, quote, from, now));
            return new QuoteSavedDto(quote.Id, quote.Number, quote.Version);
        }, cancellationToken);
}
