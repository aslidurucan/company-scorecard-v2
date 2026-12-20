using Microsoft.Extensions.Time.Testing;
using Scorecard.Application.Audit.Contracts;
using Scorecard.Application.Common;
using Scorecard.Application.Identity;
using Scorecard.Application.Identity.Contracts;
using Scorecard.Domain.Audit;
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
        result.Session!.Profile.ShouldBe(new SessionProfile("Selim Boreas", "Sahip", "Boreas Mühendislik"));
        result.Session.RefreshExpiresAt.ShouldBe(Now + TimeSpan.FromDays(7));
        fixture.Events.Staged.ShouldHaveSingleItem().Type.ShouldBe(SecurityEventType.LoginSucceeded);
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
                new FakeTimeProvider(Now), Throttle, Users, Passwords, Sessions, new FakeTokens(), new FakeOrganizations(),
                Events, new ImmediateUnitOfWork(), SessionLifetime.Default)
            .Handle(new LoginCommand(email, password, Ip), CancellationToken.None).AsTask();
    }

    private sealed class FakeUsers(User user) : IUserDirectory
    {
        public Task<User?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken) =>
            Task.FromResult(normalizedEmail == user.Email ? user : null);

        public Task<User?> FindByIdAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult(userId == user.Id ? user : null);
    }

    private sealed class FakeThrottle : ILoginThrottle
    {
        public IpAttempt NextIp { get; set; } = new(false, false);

        public bool Locked { get; set; }

        public bool LockOnFailure { get; set; }

        public List<string> Resets { get; } = [];

        public Task<IpAttempt> RegisterIpAttemptAsync(string ip, DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(NextIp);

        public List<string> FailedAttempts { get; } = [];

        /// <summary>Locked stands for "locked or past the limit": the real throttle answers null for both.</summary>
        public Task<string?> ReserveAttemptAsync(string normalizedEmail, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult(Locked ? null : "attempt-1");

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
    }
}
