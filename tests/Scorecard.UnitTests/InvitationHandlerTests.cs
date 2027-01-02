using Microsoft.Extensions.Time.Testing;
using Scorecard.Application.Audit.Contracts;
using Scorecard.Application.Common;
using Scorecard.Application.Identity;
using Scorecard.Domain.Common;
using Scorecard.Domain.Identity;
using Shouldly;

namespace Scorecard.UnitTests;

/// <summary>Spec 0008, AC-2: what the owner typed, checked field by field, and the events that carry ids only.</summary>
public class InvitationHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeInvitationStore store = new();
    private readonly FakeWork work = new();
    private readonly Owner owner = new();
    private readonly FakeUserAccess access;

    public InvitationHandlerTests() =>
        access = new FakeUserAccess(User.Create(owner.OrganizationId, "sahip@x.test", "Selim", Role.Sahip, "hash")) { ActorId = owner.UserId };

    [Fact]
    public async Task Create_EveryFieldWrong_NamesThemAll()
    {
        var result = await CreateAsync(" ", "bozuk", "yonetici");

        result.Error!.Fields.ShouldBe(new Dictionary<string, string> { ["name"] = "required", ["email"] = "invalid", ["role"] = "unknown" }, ignoreOrder: true);
        store.Pending.ShouldBeEmpty();
        work.Events.ShouldBeEmpty();
    }

    [Fact]
    public async Task Create_StoresTheHashOnly_AndRecordsWhoAndWhich()
    {
        var ready = (await CreateAsync("Ada", " Ada@Ornek.Test ", "finans")).Value;

        var invitation = store.Pending.ShouldHaveSingleItem();
        (invitation.OrganizationId, invitation.Email, invitation.Role).ShouldBe((owner.OrganizationId, "ada@ornek.test", Role.Finans));
        invitation.TokenHash.ShouldNotContain(ready.Token);
        invitation.IssuedBy.ShouldBe(owner.UserId); // spec 0009, Req 4
        work.Events.ShouldHaveSingleItem().ShouldBe(new BusinessEvent(
            BusinessEventType.InvitationCreated, Now, owner.OrganizationId, owner.UserId, $"invitation={invitation.Id} actor=user"));
    }

    /// <summary>Both could be true for an instant while the person accepts; the invitation is looked at first (plan 0008).</summary>
    [Fact]
    public async Task Create_LooksForTheInvitation_BeforeTheUser()
    {
        store.Pending.Add(Invitation.Create(owner.OrganizationId, "a@x.test", "Ada", Role.Satis, "h", null, Now));
        store.Members.Add("a@x.test");
        store.Members.Add("b@x.test");

        (await CreateAsync("Ada", "A@x.test", "satis")).Error!.Fields["email"].ShouldBe(FieldReason.AlreadyInvited);
        (await CreateAsync("Ada", "B@x.test", "satis")).Error!.Fields["email"].ShouldBe(FieldReason.AlreadyMember);
    }

    [Theory]
    [InlineData("bozuk")]
    [InlineData("")]
    [InlineData("11111111-1111-1111-1111-111111111111")]
    public async Task RenewAndCancel_UnknownOrMalformedId_AreTheSameNotFound(string id)
    {
        var renew = new RenewInvitationHandler(owner, new FakeTimeProvider(Now), work, access, store, work);
        var cancel = new CancelInvitationHandler(owner, new FakeTimeProvider(Now), work, store, work);

        (await Should.ThrowAsync<NotFoundException>(async () => await renew.Handle(new RenewInvitationCommand(id), TestContext.Current.CancellationToken))).RecordType.ShouldBe("invitation");
        (await Should.ThrowAsync<NotFoundException>(async () => await cancel.Handle(new CancelInvitationCommand(id), TestContext.Current.CancellationToken))).RecordType.ShouldBe("invitation");
        work.Events.ShouldBeEmpty();
    }

    /// <summary>Spec 0009, Req 4: whoever stopped being an active owner meanwhile makes no link, new or renewed.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CreateAndRenew_NoLongerAnActiveOwner_AreRefused_AndChangeNothing(bool disabled)
    {
        var pending = Invitation.Create(owner.OrganizationId, "a@x.test", "Ada", Role.Satis, "h", null, Now);
        store.Pending.Add(pending);
        if (disabled)
        {
            access.Actor.Disable(Now);
        }
        else
        {
            access.Actor.ChangeRole(Role.Finans);
        }

        var renewed = await new RenewInvitationHandler(owner, new FakeTimeProvider(Now), work, access, store, work)
            .Handle(new RenewInvitationCommand(pending.Id.ToString()), TestContext.Current.CancellationToken);

        (await CreateAsync("Bora", "b@x.test", "satis")).Error.ShouldBe(Error.SessionEnded);
        renewed.Error.ShouldBe(Error.SessionEnded);
        store.Pending.ShouldHaveSingleItem().TokenHash.ShouldBe("h");
        work.Events.ShouldBeEmpty();
    }

    private Task<Result<InvitationReadyDto>> CreateAsync(string? name, string? email, string? role) =>
        new CreateInvitationHandler(owner, new FakeTimeProvider(Now), work, access, store, work)
            .Handle(new CreateInvitationCommand(name, email, role), TestContext.Current.CancellationToken).AsTask();

    private sealed class Owner : ICurrentPrincipal
    {
        public Guid UserId { get; } = Guid.NewGuid();

        public Guid OrganizationId { get; } = Guid.NewGuid();

        public Role Role => Role.Sahip;

        public Guid SessionId { get; } = Guid.NewGuid();
    }
}

/// <summary>Runs the work at once and keeps the business events of work that succeeded, as the transaction does.</summary>
internal sealed class FakeWork : IUnitOfWork, IBusinessEventLog
{
    private readonly List<BusinessEvent> staged = [];

    public List<BusinessEvent> Events { get; } = [];

    /// <summary>What the database answers when another request changed the record meanwhile.</summary>
    public bool Conflict { get; set; }

    public void Add(BusinessEvent businessEvent) => staged.Add(businessEvent);

    public Task ExecuteInTransactionAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken) => work(cancellationToken);

    public async Task<Result<T>> ExecuteWithRetryAsync<T>(Func<CancellationToken, Task<Result<T>>> work, CancellationToken cancellationToken)
    {
        staged.Clear();
        var result = await work(cancellationToken);
        if (Conflict)
        {
            return Error.Conflict;
        }

        if (result.IsSuccess)
        {
            Events.AddRange(staged);
        }

        return result;
    }

    public Task SaveAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>The acting owner and, for a change, one other user; nothing is really locked.</summary>
internal sealed class FakeUserAccess(User actor, User? target = null) : IUserAccess
{
    public User Actor { get; } = actor;

    /// <summary>The session's user id where it is not the actor's own.</summary>
    public Guid ActorId { get; init; } = actor.Id;

    public Task<User?> HoldForSignInAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<User?> HoldAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(userId == ActorId ? Actor : null);

    public Task<LockedUsers> LockAsync(Guid actorId, Guid? targetId, CancellationToken cancellationToken) =>
        Task.FromResult(new LockedUsers(actorId == ActorId ? Actor : null, targetId == ActorId ? Actor : targetId == target?.Id ? target : null));

    public Task<User?> LockAcrossAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<IReadOnlyList<User>> LockOwnersAcrossAsync(Guid organizationId, CancellationToken cancellationToken) => throw new NotSupportedException();
}

/// <summary>Pending invitations in memory; a link's hash is its text reversed.</summary>
internal sealed class FakeInvitationStore : IInvitationStore
{
    public List<Invitation> Pending { get; } = [];

    public HashSet<string> Members { get; } = [];

    public List<User> Accepted { get; } = [];

    public static string HashOf(string token) => new([.. token.Reverse()]);

    public InvitationLink NewLink()
    {
        var token = $"token-{Pending.Count + 1}";
        return new InvitationLink(token, HashOf(token));
    }

    public Task<IReadOnlyList<Invitation>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Invitation>>(Pending);

    public Task<Invitation?> FindAsync(Guid invitationId, CancellationToken cancellationToken) =>
        Task.FromResult(Pending.SingleOrDefault(invitation => invitation.Id == invitationId));

    public Task<bool> IsInvitedAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        Task.FromResult(Pending.Any(invitation => invitation.Email == normalizedEmail));

    public Task<bool> IsMemberAsync(string normalizedEmail, CancellationToken cancellationToken) => Task.FromResult(Members.Contains(normalizedEmail));

    public Task<IReadOnlyList<Invitation>> LockIssuedByAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Invitation>>([.. Pending.Where(invitation => invitation.IssuedBy == userId)]);

    public void Add(Invitation invitation) => Pending.Add(invitation);

    public void Remove(Invitation invitation) => Pending.Remove(invitation);

    public Task<Invitation?> FindByTokenAsync(string token, CancellationToken cancellationToken) =>
        Task.FromResult(Pending.SingleOrDefault(invitation => invitation.TokenHash == HashOf(token)));

    public Task AcceptAsync(Invitation invitation, User user, CancellationToken cancellationToken)
    {
        Pending.Remove(invitation);
        Accepted.Add(user);
        return Task.CompletedTask;
    }

    public Task<bool> OrganizationNameExistsAsync(string name, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task OpenAsync(Organization organization, Invitation firstOwner, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<Invitation?> FindFirstAsync(Guid organizationId, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task SaveFirstAsync(Invitation invitation, CancellationToken cancellationToken) => throw new NotSupportedException();
}
