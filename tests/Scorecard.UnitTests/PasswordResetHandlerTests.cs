using Microsoft.Extensions.Time.Testing;
using Scorecard.Application.Audit.Contracts;
using Scorecard.Application.Common;
using Scorecard.Application.Identity;
using Scorecard.Application.Identity.Contracts;
using Scorecard.Domain.Audit;
using Scorecard.Domain.Common;
using Scorecard.Domain.Identity;
using Shouldly;

namespace Scorecard.UnitTests;

/// <summary>Spec 0011, Req 1, 2 and 4: the order of the checks in making and using a link, and what each writes.</summary>
public class PasswordResetHandlerTests
{
    private const string Ip = "203.0.113.9";
    private const string Good = "on-iki-harfli-parola";
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Organization = Guid.NewGuid();

    private readonly User owner = User.Create(Organization, "sahip@x.test", "Selim", Role.Sahip, "hash");
    private readonly User derya = User.Create(Organization, "derya@x.test", "Derya", Role.Satis, "old-hash");
    private readonly FakePasswordResetStore store = new();
    private readonly FakeWork work = new();
    private readonly Doubles doubles;

    public PasswordResetHandlerTests() => doubles = new Doubles(owner, derya);

    [Fact]
    public async Task Create_ShowsTheLinkOnce_AndRecordsIdsOnly()
    {
        var ready = (await CreateAsync(derya)).Value;

        var link = store.Pending.ShouldHaveSingleItem();
        ready.ShouldBe(new PasswordResetReadyDto("token-1", Now + TimeSpan.FromHours(24)));
        (link.UserId, link.IssuedBy, link.TokenHash).ShouldBe((derya.Id, owner.Id, FakePasswordResetStore.HashOf("token-1")));
        derya.Version.ShouldBe(0); // neither the password nor the user changed
        work.Events.ShouldHaveSingleItem().ShouldBe(
            new BusinessEvent(BusinessEventType.PasswordResetLinkCreated, Now, Organization, owner.Id, $"user={derya.Id} actor=user"));
    }

    [Fact]
    public async Task Create_ReplacesThePendingLink_TheScreenShowed()
    {
        var old = Pend(derya);

        (await CreateAsync(derya, old.Id)).IsSuccess.ShouldBeTrue();

        store.Pending.ShouldHaveSingleItem().Id.ShouldNotBe(old.Id);
        work.Events.ShouldHaveSingleItem().Type.ShouldBe(BusinessEventType.PasswordResetLinkCreated); // replacing is no cancellation (Req 6)
    }

    /// <summary>AC-2: what the owner saw is not what there is now.</summary>
    [Fact]
    public async Task Create_FromAnOldScreen_IsAConflict()
    {
        (await CreateAsync(derya, seen: Guid.NewGuid())).Error.ShouldBe(Error.Conflict); // used or cancelled meanwhile
        var link = Pend(derya);
        (await CreateAsync(derya, seen: null)).Error.ShouldBe(Error.Conflict); // another owner made one meanwhile
        (await CreateAsync(derya, seen: Guid.NewGuid())).Error.ShouldBe(Error.Conflict); // another owner replaced it
        derya.ChangeRole(Role.Finans);
        (await CreateAsync(derya, link.Id, version: 0)).Error.ShouldBe(Error.Conflict);
        (await CreateAsync(derya, link.Id, version: null)).Error.ShouldBe(Error.Conflict);

        store.Pending.ShouldBe([link]);
        work.Events.ShouldBeEmpty();
    }

    /// <summary>An expired link is not on the screen; it expiring while the screen was open changes nothing either.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Create_OverAnExpiredLink_Works(bool seenBeforeItExpired)
    {
        var expired = Pend(derya, Now - PasswordReset.Lifetime);

        (await CreateAsync(derya, seenBeforeItExpired ? expired.Id : null)).IsSuccess.ShouldBeTrue();

        store.Pending.ShouldHaveSingleItem().IsValid(Now).ShouldBeTrue();
    }

    [Fact]
    public async Task Create_ForOneselfOrADisabledUser_IsRefused()
    {
        (await CreateAsync(owner)).Error.ShouldBe(Error.InvalidState);
        derya.Disable(Now);
        (await CreateAsync(derya)).Error.ShouldBe(Error.InvalidState);

        store.Pending.ShouldBeEmpty();
        work.Events.ShouldBeEmpty();
    }

    /// <summary>Actor (401) → record (404) → version (409): each answer before the next is looked at.</summary>
    [Fact]
    public async Task Create_ChecksTheActorThenTheRecord()
    {
        foreach (var id in new[] { "bozuk", "", Guid.NewGuid().ToString() })
        {
            (await Should.ThrowAsync<NotFoundException>(() => CreateAsync(id, null, 7))).RecordType.ShouldBe("user");
        }

        owner.ChangeRole(Role.Finans);
        (await CreateAsync("bozuk", null, 7)).Error.ShouldBe(Error.SessionEnded);
        owner.ChangeRole(Role.Sahip);
        owner.Disable(Now);
        (await CreateAsync(derya)).Error.ShouldBe(Error.SessionEnded);
    }

    [Fact]
    public async Task Preview_ShowsWhoseLinkItIs_AndNothingForAnInvalidOne()
    {
        Pend(derya);

        (await PreviewAsync("link")).ShouldBe(new PasswordResetPreview(PasswordResetAnswer.Ok, new PasswordResetPreviewDto("Boreas", "Derya", "derya@x.test")));

        store.Pending.Clear();
        Pend(derya, Now - PasswordReset.Lifetime);
        foreach (var token in new[] { "link", "baska", "", null })
        {
            (await PreviewAsync(token)).ShouldBe(new PasswordResetPreview(PasswordResetAnswer.Invalid));
        }
    }

    /// <summary>Req 4: password, link and sessions first; Redis last, the account's lock the very last.</summary>
    [Fact]
    public async Task Complete_SetsThePassword_EndsSessions_ThenLiftsTheLock()
    {
        Pend(derya);

        (await CompleteAsync("link", Good)).Value.ShouldBe(PasswordResetAnswer.Ok);

        (derya.PasswordHash, derya.Version, derya.Role).ShouldBe(("hash-of-password", 1, Role.Satis));
        store.Pending.ShouldBeEmpty();
        doubles.Log.ShouldBe(["hash", "lock user", $"revoke {derya.Id} PasswordReset", "deactivate 1", "unlock derya@x.test"]);
        store.Saves.ShouldBe(1);
        work.Events.ShouldHaveSingleItem().ShouldBe(
            new BusinessEvent(BusinessEventType.PasswordResetCompleted, Now, Organization, null, $"user={derya.Id} actor=self"));
    }

    /// <summary>AC-7: the limits, and a refused password does not use the link up.</summary>
    [Theory]
    [InlineData(0, FieldReason.Required)]
    [InlineData(11, FieldReason.TooShort)]
    [InlineData(12, null)]
    [InlineData(128, null)]
    [InlineData(129, FieldReason.TooLong)]
    public async Task Complete_PasswordLimits(int length, string? refused)
    {
        Pend(derya);

        var result = await CompleteAsync("link", new string('p', length));

        if (refused is null)
        {
            result.Value.ShouldBe(PasswordResetAnswer.Ok);
            return;
        }

        result.Error!.Fields.ShouldBe(new Dictionary<string, string> { ["password"] = refused });
        doubles.Log.ShouldBeEmpty();
        (await CompleteAsync("link", Good)).Value.ShouldBe(PasswordResetAnswer.Ok);
    }

    /// <summary>A bad password with a bad link must not say more than the link alone; nothing is hashed for it.</summary>
    [Fact]
    public async Task Complete_InvalidLink_IsToldBeforeThePassword()
    {
        Pend(derya, Now - PasswordReset.Lifetime);

        foreach (var token in new[] { "link", "baska", null })
        {
            (await CompleteAsync(token, "kisa")).Value.ShouldBe(PasswordResetAnswer.Invalid);
        }

        doubles.Log.ShouldBeEmpty();
    }

    /// <summary>The link was good when it was looked up; what the locked row says decides.</summary>
    [Theory]
    [InlineData("used")]
    [InlineData("replaced")]
    [InlineData("expired")]
    [InlineData("disabled")]
    public async Task Complete_LinkEndedMeanwhile_ChangesNothing(string what)
    {
        Pend(derya);
        doubles.BeforeLock = () =>
        {
            switch (what)
            {
                case "disabled":
                    derya.Disable(Now);
                    break;
                case "expired":
                    doubles.Clock.Advance(PasswordReset.Lifetime);
                    break;
                default:
                    store.Pending.Clear();
                    if (what == "replaced")
                    {
                        store.Pending.Add(PasswordReset.Create(derya, "baska", owner.Id, Now));
                    }

                    break;
            }
        };

        (await CompleteAsync("link", Good)).Value.ShouldBe(PasswordResetAnswer.Invalid);

        derya.PasswordHash.ShouldBe("old-hash");
        doubles.Log.ShouldBe(["hash", "lock user"]);
        work.Events.ShouldBeEmpty();
    }

    [Fact]
    public async Task RateLimited_LooksAtNothingElse_AndRecordsOncePerWindow()
    {
        Pend(derya);
        doubles.Attempt = new IpAttempt(Limited: true, FirstInWindow: true);
        (await CompleteAsync("link", Good)).Value.ShouldBe(PasswordResetAnswer.RateLimited);
        doubles.Attempt = new IpAttempt(Limited: true, FirstInWindow: false);
        (await PreviewAsync("link")).ShouldBe(new PasswordResetPreview(PasswordResetAnswer.RateLimited));

        doubles.Security.ShouldHaveSingleItem().ShouldBe(new SecurityEvent(SecurityEventType.IpRateLimited, Now, Ip, Detail: "password-reset"));
        doubles.Log.ShouldBeEmpty();
        store.Pending.ShouldHaveSingleItem();
    }

    private PasswordReset Pend(User user, DateTimeOffset? at = null)
    {
        var link = PasswordReset.Create(user, FakePasswordResetStore.HashOf("link"), owner.Id, at ?? Now);
        store.Pending.Add(link);
        return link;
    }

    private Task<Result<PasswordResetReadyDto>> CreateAsync(User user, Guid? seen = null) => CreateAsync(user, seen, user.Version);

    private Task<Result<PasswordResetReadyDto>> CreateAsync(User user, Guid? seen, int? version) => CreateAsync(user.Id.ToString(), seen, version);

    private Task<Result<PasswordResetReadyDto>> CreateAsync(string id, Guid? seen, int? version) =>
        new CreatePasswordResetLinkHandler(new Principal(owner.Id), doubles.Clock, work, new FakeUserAccess(owner, derya), store, work)
            .Handle(new CreatePasswordResetLinkCommand(id, version, seen), TestContext.Current.CancellationToken).AsTask();

    private PasswordResetGate Gate() => new(doubles.Clock, doubles, doubles, work);

    private Task<PasswordResetPreview> PreviewAsync(string? token) =>
        new PreviewPasswordResetHandler(doubles.Clock, Gate(), store, doubles, doubles)
            .Handle(new PreviewPasswordResetQuery(token, Ip), TestContext.Current.CancellationToken).AsTask();

    private Task<Result<PasswordResetAnswer>> CompleteAsync(string? token, string? password) =>
        new CompletePasswordResetHandler(doubles.Clock, Gate(), work, store, doubles, doubles, doubles, doubles, work)
            .Handle(new CompletePasswordResetCommand(token, password, Ip), TestContext.Current.CancellationToken).AsTask();

    private sealed record Principal(Guid UserId) : ICurrentPrincipal
    {
        public Guid OrganizationId => Organization;

        public Role Role => Role.Sahip;

        public Guid SessionId { get; } = Guid.NewGuid();
    }

    /// <summary>Everything beside the link itself; <see cref="Log"/> keeps the order of what matters.</summary>
    private sealed class Doubles(User owner, User target)
        : IPasswordResetThrottle, ISecurityEventLog, IPasswordHashing, IUserDirectory, IUserAccess, ISessionStore, ILoginThrottle, IOrganizationDirectory
    {
        public FakeTimeProvider Clock { get; } = new(Now);

        public List<string> Log { get; } = [];

        public List<SecurityEvent> Security { get; } = [];

        public IpAttempt Attempt { get; set; } = new(false, false);

        /// <summary>What another request commits just before this one gets the user's row.</summary>
        public Action? BeforeLock { get; set; }

        public Task<IpAttempt> RegisterPasswordResetAttemptAsync(string ip, DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(Attempt);

        public void Add(SecurityEvent securityEvent) => Security.Add(securityEvent);

        public string Hash(string password)
        {
            Log.Add("hash");
            return "hash-of-password";
        }

        public Task<User?> LockAcrossAsync(Guid userId, CancellationToken cancellationToken)
        {
            Log.Add("lock user");
            BeforeLock?.Invoke();
            return FindByIdAsync(userId, cancellationToken);
        }

        public Task<User?> FindByIdAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult(new[] { owner, target }.SingleOrDefault(user => user.Id == userId));

        public Task<IReadOnlyList<Guid>> RevokeAllAsync(Guid userId, DateTimeOffset now, SessionRevokeReason reason, CancellationToken cancellationToken)
        {
            Log.Add($"revoke {userId} {reason}");
            return Task.FromResult<IReadOnlyList<Guid>>([Guid.NewGuid()]);
        }

        public Task DeactivateAllAsync(IReadOnlyList<Guid> sessionIds, CancellationToken cancellationToken)
        {
            Log.Add($"deactivate {sessionIds.Count}");
            return Task.CompletedTask;
        }

        public Task UnlockAsync(string normalizedEmail, CancellationToken cancellationToken)
        {
            Log.Add($"unlock {normalizedEmail}");
            return Task.CompletedTask;
        }

        public Task<string?> GetNameAsync(Guid organizationId, CancellationToken cancellationToken) => Task.FromResult<string?>("Boreas");

        public Task<User?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<User>> ListAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<User?> FindAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<User?> HoldForSignInAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<User?> HoldAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<LockedUsers> LockAsync(Guid actorId, Guid? targetId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<User>> LockOwnersAcrossAsync(Guid organizationId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public OpenedSession Open(User user, DateTimeOffset now) => throw new NotSupportedException();

        public Task ActivateAsync(Session session, DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RotateResult> RotateAsync(string refreshToken, DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Guid?> FindSessionIdAsync(string refreshToken, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Session?> RevokeAsync(Guid sessionId, DateTimeOffset now, SessionRevokeReason reason, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task DeactivateAsync(Guid sessionId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> IsActiveAsync(Guid sessionId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IpAttempt> RegisterIpAttemptAsync(string ip, DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<AttemptReservation> ReserveAttemptAsync(string normalizedEmail, DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> RegisterFailureAsync(string normalizedEmail, string attemptId, DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task ResetAsync(string normalizedEmail, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}

/// <summary>Pending password links in memory; a link's hash is its text reversed.</summary>
internal sealed class FakePasswordResetStore : IPasswordResetStore
{
    public List<PasswordReset> Pending { get; } = [];

    /// <summary>Writes with no session.</summary>
    public int Saves { get; private set; }

    public static string HashOf(string token) => new([.. token.Reverse()]);

    public PasswordResetLink NewLink() => new("token-1", HashOf("token-1"));

    public Task<PasswordReset?> FindAsync(Guid userId, CancellationToken cancellationToken) => LockAcrossAsync(userId, cancellationToken);

    public Task<PasswordReset?> LockAsync(Guid userId, CancellationToken cancellationToken) => LockAcrossAsync(userId, cancellationToken);

    public Task<IReadOnlyList<PasswordReset>> LockOfAsync(Guid userId, bool issuedToo, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PasswordReset>>([.. Pending.Where(link => link.UserId == userId || (issuedToo && link.IssuedBy == userId))]);

    public void Add(PasswordReset reset) => Pending.Add(reset);

    public void Remove(PasswordReset reset) => Pending.Remove(reset);

    public Task<PasswordReset?> FindByTokenAsync(string token, CancellationToken cancellationToken) =>
        Task.FromResult(Pending.SingleOrDefault(link => link.TokenHash == HashOf(token)));

    public Task<PasswordReset?> LockAcrossAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(Pending.SingleOrDefault(link => link.UserId == userId));

    public Task SaveAcrossAsync(CancellationToken cancellationToken)
    {
        Saves++;
        return Task.CompletedTask;
    }
}
