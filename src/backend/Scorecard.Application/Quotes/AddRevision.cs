using Mediator;
using Scorecard.Application.Audit.Contracts;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Identity;
using Scorecard.Domain.Quotes;

namespace Scorecard.Application.Quotes;

/// <summary>Adds R1, R2, … to a sent quote (spec 0004, Req 7; BR-3): earlier revisions stay as they are.</summary>
[RequiresPermission(Permission.QuotesWrite)]
public sealed record AddRevisionCommand(string Id, int? Version, string? Amount, string? ValidUntil, string? Note)
    : ICommand<Result<QuoteSavedDto>>, ITargetsRecord
{
    public string? RecordId => Id;
}

/// <summary>Answers in the order of <see cref="EditDraftHandler"/>.</summary>
public sealed class AddRevisionHandler(
    ICurrentPrincipal principal,
    IUnitOfWork unitOfWork,
    IQuoteStore quotes,
    IBusinessEventLog events,
    OrganizationCalendar calendar) : ICommandHandler<AddRevisionCommand, Result<QuoteSavedDto>>
{
    public async ValueTask<Result<QuoteSavedDto>> Handle(AddRevisionCommand command, CancellationToken cancellationToken) =>
        await unitOfWork.ExecuteWithRetryAsync<QuoteSavedDto>(async ct =>
        {
            var (quote, _) = await quotes.RequireAsync(command.Id, QuoteAccess.For(principal), ct);
            if (quote.Version != command.Version)
            {
                return Error.Conflict;
            }

            if (!quote.CanRevise)
            {
                return Error.InvalidState;
            }

            var now = calendar.Now;
            var errors = new FieldErrors();
            var terms = QuoteTerms.Read(command.Amount, command.ValidUntil, command.Note, noteRequired: true, OrganizationCalendar.DayOf(now), errors);
            if (terms is null)
            {
                return errors.ToError();
            }

            var from = quote.Status;
            if (quote.Revise().Error is { } refused)
            {
                return refused;
            }

            await unitOfWork.SaveAsync(ct); // the quote's row first: it takes the lock (A-1)
            quotes.Add(QuoteRevision.For(quote, terms, now));
            events.Add(QuoteEvents.Revised(principal, quote, from, now));
            return new QuoteSavedDto(quote.Id, quote.Number, quote.Version);
        }, cancellationToken);
}
