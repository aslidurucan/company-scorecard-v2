using Mediator;
using Scorecard.Application.Audit.Contracts;
using Scorecard.Application.Common;
using Scorecard.Application.Customers.Contracts;
using Scorecard.Application.Identity.Contracts;
using Scorecard.Domain.Common;
using Scorecard.Domain.Identity;
using Scorecard.Domain.Quotes;

namespace Scorecard.Application.Quotes;

/// <summary>What the quote form sends, as text: the server reads and refuses each field itself (spec 0004, Req 1 and 3).</summary>
/// <param name="CustomerId">A chosen customer; it wins over <paramref name="CustomerTitle"/>.</param>
/// <param name="CustomerTitle">A new customer's title; an existing one of the same title is used instead.</param>
/// <param name="OwnerId">Empty: the user themself for a new quote, the present owner for a draft.</param>
public sealed record QuoteInput(
    string? CustomerId, string? CustomerTitle, string? Title, string? Amount, string? ValidUntil, string? Note, string? OwnerId);

/// <param name="Version">The version the next change must carry.</param>
public sealed record QuoteSavedDto(Guid Id, string Number, int Version);

[RequiresPermission(Permission.QuotesWrite)]
public sealed record OpenQuoteCommand(QuoteInput Input) : ICommand<Result<QuoteSavedDto>>;

public sealed class OpenQuoteHandler(
    ICurrentPrincipal principal,
    IUnitOfWork unitOfWork,
    IQuoteStore quotes,
    QuoteInputReader reader,
    IBusinessEventLog events,
    OrganizationCalendar calendar) : ICommandHandler<OpenQuoteCommand, Result<QuoteSavedDto>>
{
    public async ValueTask<Result<QuoteSavedDto>> Handle(OpenQuoteCommand command, CancellationToken cancellationToken) =>
        await unitOfWork.ExecuteWithRetryAsync<QuoteSavedDto>(async ct =>
        {
            var now = calendar.Now;
            var today = OrganizationCalendar.DayOf(now);
            var read = await reader.ReadAsync(command.Input, QuoteAccess.For(principal), currentOwner: null, today, ct);
            if (!read.IsSuccess)
            {
                return read.Error!;
            }

            var fields = read.Value;
            var sequence = await quotes.NextSequenceAsync(today.Year, ct);
            var quote = Quote.Open(principal.OrganizationId, today.Year, sequence, fields.CustomerId, fields.OwnerId, fields.Title, now);
            quotes.Add(quote);
            await unitOfWork.SaveAsync(ct);
            quotes.Add(QuoteRevision.For(quote, fields.Terms, now));
            events.Add(QuoteEvents.Opened(principal, quote, now));
            return new QuoteSavedDto(quote.Id, quote.Number, quote.Version);
        }, cancellationToken);
}

public sealed record QuoteInputFields(Guid CustomerId, Guid OwnerId, string Title, QuoteTerms Terms);

/// <summary>
/// Reads the form's fields, all errors at once. A new customer is staged only when every field is good, so a refused
/// quote leaves none behind (AC-4).
/// </summary>
public sealed class QuoteInputReader(ICustomerCatalog customers, IOrganizationMembers members)
{
    /// <param name="currentOwner">A draft's owner: keeping it is allowed even when it can no longer be chosen (plan 0004, Risks 8).</param>
    public async Task<Result<QuoteInputFields>> ReadAsync(
        QuoteInput input, QuoteAccess access, Guid? currentOwner, DateOnly today, CancellationToken cancellationToken)
    {
        var errors = new FieldErrors();
        var title = errors.Text(QuoteFields.Title, input.Title, Quote.TitleMaxLength, required: true);
        var customerId = await ReadCustomerAsync(input.CustomerId, errors, cancellationToken);
        var customerTitle = string.IsNullOrWhiteSpace(input.CustomerId)
            ? errors.Text(QuoteFields.Customer, input.CustomerTitle, CustomerTitles.MaxLength, required: true)
            : null;
        var ownerId = await ReadOwnerAsync(input.OwnerId, access, currentOwner, errors, cancellationToken);
        var terms = QuoteTerms.Read(input.Amount, input.ValidUntil, input.Note, noteRequired: false, today, errors);
        if (errors.Any)
        {
            return errors.ToError();
        }

        var customer = customerId ?? (await customers.FindOrAddAsync(customerTitle!, cancellationToken)).Id;
        return new QuoteInputFields(customer, ownerId, title!, terms!);
    }

    private async Task<Guid?> ReadCustomerAsync(string? text, FieldErrors errors, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        // Another organization's customer and one that does not exist: the same answer (plan 0004, Risks 7).
        if (Guid.TryParse(text, out var id) && await customers.FindAsync(id, cancellationToken) is not null)
        {
            return id;
        }

        errors.Add(QuoteFields.Customer, FieldReason.Unknown);
        return null;
    }

    private async Task<Guid> ReadOwnerAsync(
        string? text, QuoteAccess access, Guid? currentOwner, FieldErrors errors, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return currentOwner ?? access.UserId;
        }

        if (Guid.TryParse(text, out var id)
            && (id == currentOwner || access.SelectableOwners(await members.ListAsync(cancellationToken)).Any(member => member.Id == id)))
        {
            return id;
        }

        errors.Add(QuoteFields.Owner, FieldReason.Unknown);
        return default;
    }
}

/// <summary>
/// The events of Req 12 in one fixed form, <c>quote=…;from=…;to=…;revision=…</c>; <c>from</c> and <c>to</c> only when
/// the state changed (plan 0004, A-3), <c>reason</c> only when the quote was lost (spec 0006, Req 12).
/// </summary>
internal static class QuoteEvents
{
    public static BusinessEvent Opened(ICurrentPrincipal principal, Quote quote, DateTimeOffset now) =>
        Event(BusinessEventType.QuoteOpened, principal, quote, now, string.Empty);

    public static BusinessEvent DraftEdited(ICurrentPrincipal principal, Quote quote, DateTimeOffset now) =>
        Event(BusinessEventType.QuoteDraftEdited, principal, quote, now, string.Empty);

    public static BusinessEvent StatusChanged(ICurrentPrincipal principal, Quote quote, QuoteStatus from, DateTimeOffset now) =>
        Event(BusinessEventType.QuoteStatusChanged, principal, quote, now, Transition(from, quote.Status) + (quote.LossReason is { } reason ? $";reason={reason.Code()}" : string.Empty));

    public static BusinessEvent Revised(ICurrentPrincipal principal, Quote quote, QuoteStatus from, DateTimeOffset now) =>
        Event(BusinessEventType.QuoteRevised, principal, quote, now, FormattableString.Invariant($"{Transition(from, quote.Status)};revision={quote.CurrentRevision}"));

    private static string Transition(QuoteStatus from, QuoteStatus to) =>
        from == to ? string.Empty : $";from={from.Code()};to={to.Code()}";

    private static BusinessEvent Event(BusinessEventType type, ICurrentPrincipal principal, Quote quote, DateTimeOffset now, string rest) =>
        new(type, now, principal.OrganizationId, principal.UserId, $"quote={quote.Id}{rest}");
}
