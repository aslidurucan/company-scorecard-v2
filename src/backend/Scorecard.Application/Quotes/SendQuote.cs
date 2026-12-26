using Mediator;
using Scorecard.Application.Audit.Contracts;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Identity;

namespace Scorecard.Application.Quotes;

/// <summary>"Gönderildi olarak işaretle" (spec 0004, Req 5): changes the state only, nothing is sent to anyone.</summary>
[RequiresPermission(Permission.QuotesWrite)]
public sealed record SendQuoteCommand(string Id, int? Version) : ICommand<Result<QuoteSavedDto>>, ITargetsRecord
{
    public string? RecordId => Id;
}

/// <summary>Answers in the order of <see cref="EditDraftHandler"/>.</summary>
public sealed class SendQuoteHandler(
    ICurrentPrincipal principal,
    IUnitOfWork unitOfWork,
    IQuoteStore quotes,
    IBusinessEventLog events,
    OrganizationCalendar calendar) : ICommandHandler<SendQuoteCommand, Result<QuoteSavedDto>>
{
    public async ValueTask<Result<QuoteSavedDto>> Handle(SendQuoteCommand command, CancellationToken cancellationToken) =>
        await unitOfWork.ExecuteWithRetryAsync<QuoteSavedDto>(async ct =>
        {
            var (quote, revision) = await quotes.RequireAsync(command.Id, QuoteAccess.For(principal), ct);
            if (quote.Version != command.Version)
            {
                return Error.Conflict;
            }

            var now = calendar.Now;
            var from = quote.Status;
            if (quote.Send(revision.ValidUntil, OrganizationCalendar.DayOf(now)).Error is { } refused)
            {
                return refused;
            }

            events.Add(QuoteEvents.StatusChanged(principal, quote, from, now));
            return new QuoteSavedDto(quote.Id, quote.Number, quote.Version);
        }, cancellationToken);
}
