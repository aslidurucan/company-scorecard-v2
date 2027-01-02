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

/// <summary>Spec 0002, Req 2–4 and 10: the order of the checks and the events they write.</summary>
public class LoginHandlerTests
{
    private const string Ip = "203.0.113.9";
    private const string Password = "correct-password";
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task UnknownEmail_StillVerifiesAPassword()
    {
        var fixture = new Fixture();

        var result = await fixture.LoginAsync("nobody@boreas.test", "anything");

        result.Status.ShouldBe(LoginStatus.InvalidCredentials);
        fixture.Passwords.Calls.ShouldBe(1);
        fixture.Events.Staged.ShouldHaveSingleItem().ShouldBe(new SecurityEvent(SecurityEventType.LoginFailed, Now, Ip, Detail: "invalid-credentials"));
    }

    [Fact]
    public async Task IpLimited_RefusesWithoutVerifying_AndRecordsOncePerWindow()
    {
        var fixture = new Fixture();
        fixture.Throttle.NextIp = new IpAttempt(Limited: true, FirstInWindow: true);

        var first = await fixture.LoginAsync(fixture.User.Email, Password);
        fixture.Throttle.NextIp = new IpAttempt(Limited: true, FirstInWindow: false);
        var second = await fixture.LoginAsync(fixture.User.Email, Password);

        first.Status.ShouldBe(LoginStatus.RateLimited);
        second.Status.ShouldBe(LoginStatus.RateLimited);
        fixture.Passwords.Calls.ShouldBe(0);
        fixture.Events.Staged.ShouldHaveSingleItem().Type.ShouldBe(SecurityEventType.IpRateLimited);
    }

    [Fact]
    public async Task Locked_RefusesEvenTheCorrectPasswordWithoutVerifying()
    {
        var fixture = new Fixture();
        fixture.Throttle.Locked = true;

        var result = await fixture.LoginAsync(fixture.User.Email, Password);

        result.Status.ShouldBe(LoginStatus.Locked);
        fixture.Passwords.Calls.ShouldBe(0);
        fixture.Sessions.Opened.ShouldBe(0);
        fixture.Events.Staged.ShouldHaveSingleItem().Detail.ShouldBe("locked");
    }

    /// <summary>Review round 2, I-1: past the budget answers as a lock does, recorded as over-budget.</summary>
    [Fact]
    public async Task OverBudget_AnswersLockedWithoutVerifying_RecordedAsOverBudget()
    {
        var fixture = new Fixture();
        fixture.Throttle.Locked = true;
        fixture.Throttle.Refusal = ReservationStatus.OverBudget;

        var result = await fixture.LoginAsync(fixture.User.Email, Password);

        result.Status.ShouldBe(LoginStatus.Locked);
        fixture.Passwords.Calls.ShouldBe(0);
        var recorded = fixture.Events.Staged.ShouldHaveSingleItem();
        recorded.Type.ShouldBe(SecurityEventType.LoginFailed);
        recorded.Detail.ShouldBe("over-budget");
    }

    [Fact]
    public async Task LockingFailure_AnswersLocked_AndRecordsFailureAndLock()
    {
        var fixture = new Fixture();
        fixture.Throttle.LockOnFailure = true;

        var result = await fixture.LoginAsync(fixture.User.Email, "wrong");

        result.Status.ShouldBe(LoginStatus.Locked);
        fixture.Throttle.FailedAttempts.ShouldBe(["attempt-1"]); // the reserved attempt is the one that failed
        fixture.Events.Staged.Select(e => e.Type).ShouldBe([SecurityEventType.LoginFailed, SecurityEventType.AccountLocked]);
        fixture.Events.Staged.ShouldAllBe(e => e.UserId == fixture.User.Id && e.OrganizationId == fixture.User.OrganizationId);
    }

    [Fact]
    public async Task Success_ResetsFailures_OpensAndActivatesASession_AndReturnsTheProfile()
    {
        var fixture = new Fixture();

        var result = await fixture.LoginAsync("  SAHIP@Boreas.Test ", Password);

        result.Status.ShouldBe(LoginStatus.Succeeded);
        fixture.Throttle.Resets.ShouldBe(["sahip@boreas.test"]);
        fixture.Sessions.Opened.ShouldBe(1);
        fixture.Sessions.Activated.ShouldBe(1);
        // Field by field: the profile now carries a list, which record equality compares by reference (plan 0003, L-1).
        var profile = result.Session!.Profile;
        profile.Name.ShouldBe("Selim Boreas");
        profile.Role.ShouldBe("Sahip");
        profile.OrganizationName.ShouldBe("Boreas Mühendislik");
        profile.Permissions.ShouldBe(["expenses.read", "jobs.read", "quotes.read", "quotes.write", "scorecard.read", "targets.write", "users.read", "users.write"]);
        result.Session.RefreshExpiresAt.ShouldBe(Now + TimeSpan.FromDays(7));
        fixture.Events.Staged.ShouldHaveSingleItem().Type.ShouldBe(SecurityEventType.LoginSucceeded);
    }

    /// <summary>
    /// Spec 0009, AC-2: a disabled user with the right password takes exactly the steps of a wrong password — one check,
    /// one counted failure, one event — and only the event names the reason.
    /// </summary>
    [Theory]
    [InlineData(false, LoginStatus.InvalidCredentials)]
    [InlineData(true, LoginStatus.Locked)]
    public async Task DisabledUser_RightPassword_TakesTheStepsOfAWrongOne(bool lockOnFailure, LoginStatus expected)
    {
        var disabled = new Fixture();
        disabled.User.Disable(Now);
        var wrong = new Fixture();
        foreach (var fixture in new[] { disabled, wrong })
        {
            fixture.Throttle.LockOnFailure = lockOnFailure;
            (await fixture.LoginAsync(fixture.User.Email, fixture == wrong ? "wrong" : Password)).ShouldBe(new LoginResult(expected));
            fixture.Passwords.Calls.ShouldBe(1);
            fixture.Throttle.FailedAttempts.ShouldBe(["attempt-1"]);
            fixture.Throttle.Resets.ShouldBeEmpty();
            fixture.Users.Holds.ShouldBe(0);
            fixture.Sessions.Opened.ShouldBe(0);
        }

        disabled.Events.Staged.Select(e => e.Type).ShouldBe(wrong.Events.Staged.Select(e => e.Type));
        disabled.Events.Staged[0].Detail.ShouldBe("user-disabled");
        wrong.Events.Staged[0].Detail.ShouldBe("invalid-credentials");
    }

    /// <summary>Disabled between the first read and the session: the locked read decides.</summary>
    [Fact]
    public async Task DisabledWhileSigningIn_OpensNoSession_AndCountsAsAFailure()
    {
        var fixture = new Fixture();
        fixture.Users.BeforeHold = user => user.Disable(Now);

        var result = await fixture.LoginAsync(fixture.User.Email, Password);

        result.Status.ShouldBe(LoginStatus.InvalidCredentials);
        fixture.Sessions.Opened.ShouldBe(0);
        fixture.Throttle.FailedAttempts.ShouldBe(["attempt-1"]);
        fixture.Events.Staged.ShouldHaveSingleItem().Detail.ShouldBe("user-disabled");
    }

    /// <summary>Spec 0011, AC-4: the password was right when checked and is the old one when the session would open.</summary>
    [Fact]
    public async Task PasswordChangedWhileSigningIn_OpensNoSession_AndCountsAsAWrongPassword()
    {
        var fixture = new Fixture();
        fixture.Users.BeforeHold = user => user.ChangePassword("new-hash");

        var result = await fixture.LoginAsync(fixture.User.Email, Password);

        result.ShouldBe(new LoginResult(LoginStatus.InvalidCredentials));
        fixture.Sessions.Opened.ShouldBe(0);
        fixture.Throttle.Resets.ShouldBeEmpty();
        fixture.Throttle.FailedAttempts.ShouldBe(["attempt-1"]);
        fixture.Events.Staged.ShouldHaveSingleItem().Detail.ShouldBe("password-changed");
    }

    private sealed class Fixture
    {
        public Fixture()
        {
            User = User.Create(Guid.NewGuid(), "sahip@boreas.test", "Selim Boreas", Role.Sahip, "hash");
            Users = new FakeUsers(User);
        }

        public User User { get; }

        public FakeUsers Users { get; }

        public FakeThrottle Throttle { get; } = new();

        public FakePasswords Passwords { get; } = new();

        public FakeSessions Sessions { get; } = new();

        public FakeEvents Events { get; } = new();

        public Task<LoginResult> LoginAsync(string email, string password) => new LoginHandler(
                new FakeTimeProvider(Now), Throttle, Users, Users, Passwords, Sessions, new FakeTokens(), new FakeOrganizations(),
                Events, new ImmediateUnitOfWork(), SessionLifetime.Default)
            .Handle(new LoginCommand(email, password, Ip), CancellationToken.None).AsTask();
    }

    private sealed class FakeUsers(User user) : IUserDirectory, IUserAccess
    {
        public int Holds { get; private set; }

        /// <summary>What another request commits just before this one gets the row.</summary>
        public Action<User>? BeforeHold { get; set; }

        public Task<User?> HoldForSignInAsync(Guid userId, CancellationToken cancellationToken)
        {
            Holds++;
            BeforeHold?.Invoke(user);
            return Task.FromResult(userId == user.Id ? user : null);
        }

        public Task<User?> HoldAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<LockedUsers> LockAsync(Guid actorId, Guid? targetId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<User?> LockAcrossAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<User>> LockOwnersAcrossAsync(Guid organizationId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<User?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken) =>
            Task.FromResult(normalizedEmail == user.Email ? user : null);

        public Task<User?> FindByIdAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult(userId == user.Id ? user : null);

        public Task<IReadOnlyList<User>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<User>>([user]);

        public Task<User?> FindAsync(Guid userId, CancellationToken cancellationToken) => FindByIdAsync(userId, cancellationToken);
    }

    private sealed class FakeThrottle : ILoginThrottle
    {
        public IpAttempt NextIp { get; set; } = new(false, false);

        public bool Locked { get; set; }

        public bool LockOnFailure { get; set; }

        public List<string> Resets { get; } = [];

        public Task<IpAttempt> RegisterIpAttemptAsync(string ip, DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(NextIp);

        public List<string> FailedAttempts { get; } = [];

        /// <summary>Locked: the reservation is refused, as <see cref="Refusal"/> (a lock or past the budget).</summary>
        public ReservationStatus Refusal { get; set; } = ReservationStatus.Locked;

        public Task<AttemptReservation> ReserveAttemptAsync(string normalizedEmail, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult(Locked ? new AttemptReservation(Refusal) : new AttemptReservation(ReservationStatus.Reserved, "attempt-1"));

        public Task<bool> RegisterFailureAsync(string normalizedEmail, string attemptId, DateTimeOffset now, CancellationToken cancellationToken)
        {
            FailedAttempts.Add(attemptId);
            return Task.FromResult(LockOnFailure);
        }

        public Task ResetAsync(string normalizedEmail, CancellationToken cancellationToken)
        {
            Resets.Add(normalizedEmail);
            return Task.CompletedTask;
        }

        public Task UnlockAsync(string normalizedEmail, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakePasswords : IPasswordVerifier
    {
        public int Calls { get; private set; }

        public bool Verify(User? user, string password)
        {
            Calls++;
            return user is not null && password == Password;
        }
    }

    private sealed class FakeSessions : ISessionStore
    {
        public int Opened { get; private set; }

        public int Activated { get; private set; }

        public OpenedSession Open(User user, DateTimeOffset now)
        {
            Opened++;
            return new OpenedSession(Session.Open(user.Id, user.OrganizationId, now), "refresh-token");
        }

        public Task ActivateAsync(Session session, DateTimeOffset now, CancellationToken cancellationToken)
        {
            Activated++;
            return Task.CompletedTask;
        }

        public Task<RotateResult> RotateAsync(string refreshToken, DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Guid?> FindSessionIdAsync(string refreshToken, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Session?> RevokeAsync(Guid sessionId, DateTimeOffset now, SessionRevokeReason reason, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task DeactivateAsync(Guid sessionId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<Guid>> RevokeAllAsync(Guid userId, DateTimeOffset now, SessionRevokeReason reason, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task DeactivateAllAsync(IReadOnlyList<Guid> sessionIds, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> IsActiveAsync(Guid sessionId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeTokens : ITokenIssuer
    {
        public AccessToken Issue(Guid userId, Guid organizationId, Role role, Guid sessionId, DateTimeOffset now) =>
            new("access-token", now.AddMinutes(15));
    }

    private sealed class FakeOrganizations : IOrganizationDirectory
    {
        public Task<string?> GetNameAsync(Guid organizationId, CancellationToken cancellationToken) => Task.FromResult<string?>("Boreas Mühendislik");
    }

    private sealed class FakeEvents : ISecurityEventLog
    {
        public List<SecurityEvent> Staged { get; } = [];

        public void Add(SecurityEvent securityEvent) => Staged.Add(securityEvent);
    }

    private sealed class ImmediateUnitOfWork : IUnitOfWork
    {
        public Task ExecuteInTransactionAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken) => work(cancellationToken);

        public Task<Result<T>> ExecuteWithRetryAsync<T>(Func<CancellationToken, Task<Result<T>>> work, CancellationToken cancellationToken) => work(cancellationToken);

        public Task SaveAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
