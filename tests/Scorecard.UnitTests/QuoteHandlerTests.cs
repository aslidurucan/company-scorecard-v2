using Microsoft.Extensions.Time.Testing;
using Scorecard.Application.Audit.Contracts;
using Scorecard.Application.Common;
using Scorecard.Application.Customers.Contracts;
using Scorecard.Application.Identity.Contracts;
using Scorecard.Application.Quotes;
using Scorecard.Application.Quotes.Contracts;
using Scorecard.Domain.Common;
using Scorecard.Domain.Identity;
using Scorecard.Domain.Quotes;
using Shouldly;

namespace Scorecard.UnitTests;

/// <summary>
/// Spec 0004, AC-4, AC-6 and AC-12 on the change handlers: the order of refusals (record, version, state, fields),
/// what a refusal leaves staged, and that the quote's row is saved before its revision (plan 0004, A-1).
/// </summary>
public class QuoteHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly QuoteInput Good = new(null, "İnci Gıda", "Pompa", "10", "2027-01-01", null, null);
    private static readonly QuoteInput Bad = Good with { Amount = "0" };

    [Fact]
    public async Task Refusals_ComeInTheFixedOrder()
    {
        var world = new World();
        var draft = world.Add(QuoteStatus.Taslak);
        var sent = world.Add(QuoteStatus.Gonderildi);

        await Should.ThrowAsync<NotFoundException>(async () => await world.EditAsync(Guid.NewGuid().ToString(), 1, Bad));
        await Should.ThrowAsync<NotFoundException>(async () => await world.EditAsync("bozuk", 1, Bad));
        (await world.EditAsync(sent.Id.ToString(), sent.Version - 1, Bad)).Error!.Kind.ShouldBe(ErrorKind.Conflict); // stale and sent
        (await world.EditAsync(sent.Id.ToString(), null, Bad)).Error!.Kind.ShouldBe(ErrorKind.Conflict);
        (await world.EditAsync(sent.Id.ToString(), sent.Version, Bad)).Error!.Kind.ShouldBe(ErrorKind.InvalidState); // sent, bad field
        (await world.EditAsync(draft.Id.ToString(), draft.Version, Bad)).Error!.Kind.ShouldBe(ErrorKind.Validation);
        world.CustomersAdded.ShouldBe(0);
        world.Events.ShouldBeEmpty();
        world.Saves.ShouldBe(0);
    }

    [Fact]
    public async Task Open_BadField_StagesNoCustomerQuoteOrEvent()
    {
        var world = new World();

        (await world.OpenAsync(Bad)).Error!.Fields.Keys.ShouldBe(["amount"]);

        (world.CustomersAdded, world.Quotes.Count, world.Events.Count).ShouldBe((0, 0, 0));
    }

    [Fact]
    public async Task Changes_SaveTheQuoteBeforeTheRevision()
    {
        var world = new World();
        var draft = world.Add(QuoteStatus.Taslak);
        var sent = world.Add(QuoteStatus.Gonderildi);
        var amountAtSave = 0m;
        var revisionsAtSave = 0;
        world.OnSave = () => (amountAtSave, revisionsAtSave) = (world.Revisions[0].AmountValue, world.Revisions.Count);

        await world.EditAsync(draft.Id.ToString(), draft.Version, Good);
        amountAtSave.ShouldBe(1m); // still the old amount when the quote's row was written
        world.Revisions[0].AmountValue.ShouldBe(10m);

        await world.ReviseAsync(sent.Id.ToString(), sent.Version);
        revisionsAtSave.ShouldBe(2);
        world.Revisions.Count.ShouldBe(3);
    }

    /// <summary>Satış naming someone else, and Sahip naming a Finans user, are refused; a draft's present owner may stay.</summary>
    [Fact]
    public async Task Owner_FollowsTheRole()
    {
        var world = new World { Role = Role.Satis };
        (await world.OpenAsync(Good with { OwnerId = world.Other.Id.ToString() })).Error!.Fields["owner"].ShouldBe(FieldReason.Unknown);
        (await world.OpenAsync(Good)).IsSuccess.ShouldBeTrue();
        world.Quotes[^1].OwnerId.ShouldBe(world.UserId);

        world.Role = Role.Sahip;
        (await world.OpenAsync(Good with { OwnerId = world.Accountant.Id.ToString() })).Error!.Fields["owner"].ShouldBe(FieldReason.Unknown);
        (await world.OpenAsync(Good with { OwnerId = world.Other.Id.ToString() })).IsSuccess.ShouldBeTrue();
        world.Quotes[^1].OwnerId.ShouldBe(world.Other.Id);

        var draft = world.Add(QuoteStatus.Taslak, world.Accountant.Id);
        (await world.EditAsync(draft.Id.ToString(), draft.Version, Good with { OwnerId = world.Accountant.Id.ToString() })).IsSuccess.ShouldBeTrue();
        draft.OwnerId.ShouldBe(world.Accountant.Id);
    }

    /// <summary>In-memory ports; the user is a Sahip unless the test says otherwise.</summary>
    private sealed class World : ICurrentPrincipal, IUnitOfWork, IQuoteStore, ICustomerCatalog, IOrganizationMembers, IBusinessEventLog
    {
        private readonly OrganizationCalendar calendar = new(new FakeTimeProvider(Now));

        public Guid UserId { get; } = Guid.NewGuid();

        public Guid OrganizationId { get; } = Guid.NewGuid();

        public Guid SessionId { get; } = Guid.NewGuid();

        public Role Role { get; set; } = Role.Sahip;

        public OrganizationMember Other { get; } = new(Guid.NewGuid(), "Derya", Role.Satis, true);

        public OrganizationMember Accountant { get; } = new(Guid.NewGuid(), "Emre", Role.Finans, true);

        public List<Quote> Quotes { get; } = [];

        public List<QuoteRevision> Revisions { get; } = [];

        public List<BusinessEvent> Events { get; } = [];

        public int CustomersAdded { get; private set; }

        public int Saves { get; private set; }

        public Action? OnSave { get; set; }

        private QuoteInputReader Reader => new(this, this);

        public Quote Add(QuoteStatus status, Guid? owner = null)
        {
            var quote = Quote.Open(OrganizationId, 2026, Quotes.Count + 1, Guid.NewGuid(), owner ?? UserId, "eski", Now);
            Revisions.Add(QuoteRevision.For(quote, new QuoteTerms(Money.Lira(1m), new DateOnly(2027, 1, 1), null), Now));
            if (status == QuoteStatus.Gonderildi)
            {
                quote.Send(new DateOnly(2027, 1, 1), new DateOnly(2026, 12, 20));
            }

            Quotes.Add(quote);
            return quote;
        }

        public async Task<Result<QuoteSavedDto>> OpenAsync(QuoteInput input) =>
            await new OpenQuoteHandler(this, this, this, Reader, this, calendar).Handle(new OpenQuoteCommand(input), TestContext.Current.CancellationToken);

        public async Task<Result<QuoteSavedDto>> EditAsync(string id, int? version, QuoteInput input) =>
            await new EditDraftHandler(this, this, this, Reader, this, calendar).Handle(new EditDraftCommand(id, version, input), TestContext.Current.CancellationToken);

        public async Task<Result<QuoteSavedDto>> ReviseAsync(string id, int version) =>
            await new AddRevisionHandler(this, this, this, this, calendar)
                .Handle(new AddRevisionCommand(id, version, "20", "2027-01-01", "not"), TestContext.Current.CancellationToken);

        Task IUnitOfWork.ExecuteInTransactionAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken) => work(cancellationToken);

        Task<Result<T>> IUnitOfWork.ExecuteWithRetryAsync<T>(Func<CancellationToken, Task<Result<T>>> work, CancellationToken cancellationToken) =>
            work(cancellationToken);

        Task IUnitOfWork.SaveAsync(CancellationToken cancellationToken)
        {
            Saves++;
            OnSave?.Invoke();
            return Task.CompletedTask;
        }

        Task<CurrentQuote?> IQuoteStore.FindAsync(Guid id, QuoteAccess access, CancellationToken cancellationToken) =>
            Task.FromResult(Quotes.SingleOrDefault(quote => quote.Id == id) is { } found
                ? new CurrentQuote(found, Revisions.Last(revision => revision.QuoteId == id))
                : null);

        Task<int> IQuoteStore.NextSequenceAsync(int year, CancellationToken cancellationToken) => Task.FromResult(Quotes.Count + 1);

        void IQuoteStore.Add(Quote quote) => Quotes.Add(quote);

        void IQuoteStore.Add(QuoteRevision revision) => Revisions.Add(revision);

        Task<IReadOnlyList<QuoteRevision>> IQuoteStore.RevisionsAsync(Guid quoteId, QuoteAccess access, CancellationToken cancellationToken) => throw new NotSupportedException();

        Task<IReadOnlyList<CurrentQuote>> IQuoteStore.ListAsync(QuoteAccess access, QuoteFilter filter, QuoteCursor? before, int take, CancellationToken cancellationToken) => throw new NotSupportedException();

        Task<int> IQuoteStore.CountAsync(QuoteAccess access, QuoteFilter filter, CancellationToken cancellationToken) => throw new NotSupportedException();

        Task<PipelineTotal> IQuoteStore.TotalAsync(QuoteAccess access, CancellationToken cancellationToken) => throw new NotSupportedException();

        Task<IReadOnlyList<CurrentQuote>> IQuoteStore.ListClosedAsync(QuoteAccess access, QuoteFilter filter, ClosedQuoteCursor? before, int take, CancellationToken cancellationToken) => throw new NotSupportedException();

        Task<QuoteOutcomes> IQuoteStore.OutcomesAsync(QuoteAccess access, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) => throw new NotSupportedException();

        Task<bool> IQuoteStore.AnyAsync(QuoteAccess access, CancellationToken cancellationToken) => throw new NotSupportedException();

        Task<IReadOnlyList<Guid>> IQuoteStore.OwnerIdsAsync(QuoteAccess access, CancellationToken cancellationToken) => throw new NotSupportedException();

        Task<IReadOnlyDictionary<Guid, QuoteReference>> IQuoteStore.ReferencesAsync(IReadOnlyCollection<Guid> ids, QuoteAccess access, CancellationToken cancellationToken) => throw new NotSupportedException();

        Task<CustomerRef?> ICustomerCatalog.FindAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult<CustomerRef?>(null);

        Task<CustomerRef> ICustomerCatalog.FindOrAddAsync(string title, CancellationToken cancellationToken)
        {
            CustomersAdded++;
            return Task.FromResult(new CustomerRef(Guid.NewGuid(), title));
        }

        Task<IReadOnlyDictionary<Guid, string>> ICustomerCatalog.TitlesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) => throw new NotSupportedException();

        Task<IReadOnlyList<CustomerRef>> ICustomerCatalog.SearchAsync(string text, int limit, CancellationToken cancellationToken) => throw new NotSupportedException();

        Task<IReadOnlyList<OrganizationMember>> IOrganizationMembers.ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<OrganizationMember>>([new(UserId, "Selim", Role, true), Other, Accountant]);

        void IBusinessEventLog.Add(BusinessEvent businessEvent) => Events.Add(businessEvent);
    }
}
