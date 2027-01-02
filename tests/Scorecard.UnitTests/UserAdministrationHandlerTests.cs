using Microsoft.Extensions.Time.Testing;
using Scorecard.Application.Audit.Contracts;
using Scorecard.Application.Common;
using Scorecard.Application.Identity;
using Scorecard.Application.Identity.Contracts;
using Scorecard.Domain.Common;
using Scorecard.Domain.Identity;
using Shouldly;

namespace Scorecard.UnitTests;

/// <summary>Spec 0009, Req 1–5 and 7: the order of the checks, and what one change writes.</summary>
public class UserAdministrationHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Organization = Guid.NewGuid();

    private readonly User owner = User.Create(Organization, "sahip@x.test", "Selim", Role.Sahip, "hash");
    private readonly User derya = User.Create(Organization, "derya@x.test", "Derya", Role.Satis, "hash");
    private readonly FakeInvitationStore invitations = new();
    private readonly FakePasswordResetStore resets = new();
    private readonly FakeWork work = new();
    private readonly FakeSessions sessions = new();

    [Fact]
    public async Task ChangeRole_EndsTheSessions_AndRecordsBothRoles()
    {
        var saved = (await RoleAsync(derya, "finans")).Value;

        saved.ShouldBe(new UserDetailDto(derya.Id, "Derya", "derya@x.test", "Finans", "Boreas", "active", 1, "finans", IsSelf: false, PasswordReset: null));
        sessions.Log.ShouldBe([$"revoke {derya.Id} RoleChanged", "deactivate 1"]);
        work.Events.ShouldHaveSingleItem().ShouldBe(
            new BusinessEvent(BusinessEventType.UserRoleChanged, Now, Organization, owner.Id, $"user={derya.Id} from=satis to=finans"));
    }

    [Fact]
    public async Task SameRole_Succeeds_AndChangesNothing()
    {
        (await RoleAsync(derya, "satis")).Value.Version.ShouldBe(0);

        sessions.Log.ShouldBeEmpty();
        work.Events.ShouldBeEmpty();
    }

    [Fact]
    public async Task DisableThenEnable_OnlyDisablingEndsSessions()
    {
        (await DisableAsync(derya)).Value.Status.ShouldBe("disabled");
        sessions.Log.ShouldBe([$"revoke {derya.Id} UserDisabled", "deactivate 1"]);
        sessions.Log.Clear();

        var enabled = (await EnableAsync(derya)).Value;

        (enabled.Status, enabled.RoleCode, enabled.Version).ShouldBe(("active", "satis", 2));
        sessions.Log.ShouldBeEmpty();
        work.Events.Select(e => (e.Type, e.Detail)).ShouldBe(
            [(BusinessEventType.UserDisabled, $"user={derya.Id}"), (BusinessEventType.UserEnabled, $"user={derya.Id}")]);
    }

    /// <summary>AC-4: with a request made by hand too; another owner must do it.</summary>
    [Fact]
    public async Task OwnRecord_IsRefused()
    {
        (await RoleAsync(owner, "finans")).Error.ShouldBe(Error.InvalidState);
        (await DisableAsync(owner)).Error.ShouldBe(Error.InvalidState);
        (await EnableAsync(owner)).Error.ShouldBe(Error.InvalidState);

        owner.IsActiveOwner.ShouldBeTrue();
        work.Events.ShouldBeEmpty();
    }

    /// <summary>AC-2: a disabled user's role does not change, and no change is made twice.</summary>
    [Fact]
    public async Task WrongState_IsRefused()
    {
        (await EnableAsync(derya)).Error.ShouldBe(Error.InvalidState);
        derya.Disable(Now);

        (await RoleAsync(derya, "finans")).Error.ShouldBe(Error.InvalidState);
        (await DisableAsync(derya)).Error.ShouldBe(Error.InvalidState);
        derya.Role.ShouldBe(Role.Satis);
    }

    /// <summary>Actor (401) → record (404) → version (409) → state (409) → field (400): each answer before the next is looked at.</summary>
    [Fact]
    public async Task Checks_AnswerInOrder()
    {
        (await RoleAsync(derya, "yonetici")).Error!.Fields.ShouldBe(new Dictionary<string, string> { ["role"] = FieldReason.Unknown });
        (await RoleAsync(derya, " ")).Error!.Fields.ShouldBe(new Dictionary<string, string> { ["role"] = FieldReason.Required });
        (await RoleAsync(derya, "yonetici", version: 7)).Error.ShouldBe(Error.Conflict);
        (await RoleAsync(derya, "finans", version: null)).Error.ShouldBe(Error.Conflict);
        foreach (var id in new[] { "bozuk", "", Guid.NewGuid().ToString() })
        {
            (await Should.ThrowAsync<NotFoundException>(() => RoleAsync(id, "yonetici", 7))).RecordType.ShouldBe("user");
        }

        owner.ChangeRole(Role.Finans);
        (await RoleAsync("bozuk", "yonetici", 7)).Error.ShouldBe(Error.SessionEnded);
        owner.ChangeRole(Role.Sahip);
        owner.Disable(Now);
        (await DisableAsync(derya)).Error.ShouldBe(Error.SessionEnded);
        sessions.Log.ShouldBeEmpty();
        work.Events.ShouldBeEmpty();
    }

    /// <summary>Req 4: only the links the leaving owner made go; staying an owner keeps them.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LeavingOwner_LosesTheLinksTheyMade(bool disable)
    {
        var ece = User.Create(Organization, "ece@x.test", "Ece", Role.Sahip, "hash");
        var hers = Invite("a@x.test", ece.Id);
        var his = Invite("b@x.test", owner.Id);
        var operators = Invite("c@x.test", null);

        (await RoleAsync(ece, "sahip")).IsSuccess.ShouldBeTrue();
        invitations.Pending.Count.ShouldBe(3);
        (disable ? await DisableAsync(ece) : await RoleAsync(ece, "satis")).IsSuccess.ShouldBeTrue();

        invitations.Pending.ShouldBe([his, operators]);
        work.Events.Count.ShouldBe(2);
        work.Events[1].ShouldBe(new BusinessEvent(BusinessEventType.InvitationCancelled, Now, Organization, owner.Id, $"invitation={hers.Id} actor=user"));
    }

    /// <summary>Spec 0011, Req 3: the person's own link ends with their role or access; an expired one goes without an event.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task Change_CancelsTheUsersOwnPasswordLink(bool disable, bool expired)
    {
        resets.Pending.Add(PasswordReset.Create(derya, "h", issuedBy: null, expired ? Now - PasswordReset.Lifetime : Now));

        var changed = (disable ? await DisableAsync(derya) : await RoleAsync(derya, "finans")).Value;

        changed.PasswordReset.ShouldBeNull();
        resets.Pending.ShouldBeEmpty();
        work.Events.Skip(1).ShouldBe(expired
            ? []
            : [new BusinessEvent(BusinessEventType.PasswordResetLinkCancelled, Now, Organization, owner.Id, $"user={derya.Id} actor=user")]);
    }

    [Fact]
    public async Task SameRole_KeepsThePasswordLink_AndStillShowsIt()
    {
        var link = PasswordReset.Create(derya, "h", owner.Id, Now);
        resets.Pending.Add(link);

        (await RoleAsync(derya, "satis")).Value.PasswordReset.ShouldBe(new PendingPasswordResetDto(link.Id, link.ExpiresAt));

        resets.Pending.ShouldBe([link]);
    }

    /// <summary>Spec 0011, Req 3: the links a leaving owner made for others end; another owner's and the operator's stay.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LeavingOwner_LosesThePasswordLinksTheyMade(bool disable)
    {
        var ece = User.Create(Organization, "ece@x.test", "Ece", Role.Sahip, "hash");
        User[] people = [.. "abc".Select(name => User.Create(Organization, $"{name}@x.test", $"{name}", Role.Satis, "hash"))];
        resets.Pending.AddRange(
        [
            PasswordReset.Create(people[0], "h1", ece.Id, Now), PasswordReset.Create(people[1], "h2", owner.Id, Now), PasswordReset.Create(people[2], "h3", null, Now),
        ]);

        (disable ? await DisableAsync(ece) : await RoleAsync(ece, "satis")).IsSuccess.ShouldBeTrue();

        resets.Pending.Select(link => link.UserId).ShouldBe([people[1].Id, people[2].Id]);
        work.Events[1].ShouldBe(new BusinessEvent(
            BusinessEventType.PasswordResetLinkCancelled, Now, Organization, owner.Id, $"user={people[0].Id} actor=user"));
    }

    private Invitation Invite(string email, Guid? issuedBy)
    {
        var invitation = Invitation.Create(Organization, email, "Kişi", Role.Satis, email, issuedBy, Now);
        invitations.Pending.Add(invitation);
        return invitation;
    }

    private UserAdministration For(User? target)
    {
        var principal = new Principal(owner.Id);
        return new UserAdministration(
            principal, new FakeTimeProvider(Now), work, new FakeUserAccess(owner, target), sessions, invitations, resets, new Organizations(), work);
    }

    private Task<Result<UserDetailDto>> RoleAsync(User user, string role) => RoleAsync(user, role, user.Version);

    private Task<Result<UserDetailDto>> RoleAsync(User user, string role, int? version) =>
        new ChangeUserRoleHandler(For(user)).Handle(new ChangeUserRoleCommand(user.Id.ToString(), role, version), TestContext.Current.CancellationToken).AsTask();

    private Task<Result<UserDetailDto>> RoleAsync(string id, string role, int? version) =>
        new ChangeUserRoleHandler(For(derya)).Handle(new ChangeUserRoleCommand(id, role, version), TestContext.Current.CancellationToken).AsTask();

    private Task<Result<UserDetailDto>> DisableAsync(User user) =>
        new DisableUserHandler(For(user)).Handle(new DisableUserCommand(user.Id.ToString(), user.Version), TestContext.Current.CancellationToken).AsTask();

    private Task<Result<UserDetailDto>> EnableAsync(User user) =>
        new EnableUserHandler(For(user)).Handle(new EnableUserCommand(user.Id.ToString(), user.Version), TestContext.Current.CancellationToken).AsTask();

    private sealed record Principal(Guid UserId) : ICurrentPrincipal
    {
        public Guid OrganizationId => Organization;

        public Role Role => Role.Sahip;

        public Guid SessionId { get; } = Guid.NewGuid();
    }

    private sealed class Organizations : IOrganizationDirectory
    {
        public Task<string?> GetNameAsync(Guid organizationId, CancellationToken cancellationToken) => Task.FromResult<string?>("Boreas");
    }

    private sealed class FakeSessions : ISessionStore
    {
        public List<string> Log { get; } = [];

        public Task<IReadOnlyList<Guid>> RevokeAllAsync(Guid userId, DateTimeOffset now, SessionRevokeReason reason, CancellationToken cancellationToken)
        {
            Log.Add($"revoke {userId} {reason}");
            return Task.FromResult<IReadOnlyList<Guid>>([Guid.NewGuid()]);
        }

        public Task DeactivateAllAsync(IReadOnlyList<Guid> sessionIds, CancellationToken cancellationToken)
        {
            if (sessionIds.Count > 0)
            {
                Log.Add($"deactivate {sessionIds.Count}");
            }

            return Task.CompletedTask;
        }

        public OpenedSession Open(User user, DateTimeOffset now) => throw new NotSupportedException();

        public Task ActivateAsync(Session session, DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RotateResult> RotateAsync(string refreshToken, DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Guid?> FindSessionIdAsync(string refreshToken, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Session?> RevokeAsync(Guid sessionId, DateTimeOffset now, SessionRevokeReason reason, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task DeactivateAsync(Guid sessionId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> IsActiveAsync(Guid sessionId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
