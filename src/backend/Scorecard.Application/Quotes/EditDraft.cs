using Mediator;
using Scorecard.Application.Audit.Contracts;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Identity;

namespace Scorecard.Application.Quotes;

/// <summary>Changes a draft's fields; the revision stays R0 (spec 0004, Req 6).</summary>
/// <param name="Version">The version the form was filled from.</param>
[RequiresPermission(Permission.QuotesWrite)]
public sealed record EditDraftCommand(string Id, int? Version, QuoteInput Input) : ICommand<Result<QuoteSavedDto>>, ITargetsRecord
{
    public string? RecordId => Id;
}

/// <summary>
/// Every change answers in this order: role (403), record and owner (404), version (409), state (409), fields (400).
/// So a wrong field never tells that someone else's quote exists.
/// </summary>
public sealed class EditDraftHandler(
    ICurrentPrincipal principal,
    IUnitOfWork unitOfWork,
    IQuoteStore quotes,
    QuoteInputReader reader,
    IBusinessEventLog events,
    OrganizationCalendar calendar) : ICommandHandler<EditDraftCommand, Result<QuoteSavedDto>>
{
    public async ValueTask<Result<QuoteSavedDto>> Handle(EditDraftCommand command, CancellationToken cancellationToken) =>
        await unitOfWork.ExecuteWithRetryAsync<QuoteSavedDto>(async ct =>
        {
            var access = QuoteAccess.For(principal);
            var (quote, revision) = await quotes.RequireAsync(command.Id, access, ct);
            if (quote.Version != command.Version)
            {
                return Error.Conflict;
            }

            if (!quote.CanEdit)
            {
                return Error.InvalidState;
            }

            var now = calendar.Now;
            var read = await reader.ReadAsync(command.Input, access, quote.OwnerId, OrganizationCalendar.DayOf(now), ct);
            if (!read.IsSuccess)
            {
                return read.Error!;
            }

            var fields = read.Value;
            if (quote.EditDraft(fields.CustomerId, fields.OwnerId, fields.Title).Error is { } refused)
            {
                return refused;
            }

            await unitOfWork.SaveAsync(ct); // the quote's row first: it takes the lock (A-1)
            revision.ReplaceDraft(quote, fields.Terms);
            events.Add(QuoteEvents.DraftEdited(principal, quote, now));
            return new QuoteSavedDto(quote.Id, quote.Number, quote.Version);
        }, cancellationToken);
}
