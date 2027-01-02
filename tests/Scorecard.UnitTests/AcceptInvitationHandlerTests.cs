using Microsoft.Extensions.Time.Testing;
using Scorecard.Application.Audit.Contracts;
using Scorecard.Application.Identity;
using Scorecard.Domain.Audit;
using Scorecard.Domain.Common;
using Scorecard.Domain.Identity;
using Shouldly;

namespace Scorecard.UnitTests;

/// <summary>Spec 0008, Req 3: the order of the checks — IP limit, link, password, e-mail, accept — and what each records.</summary>
public class AcceptInvitationHandlerTests
{
    private const string Ip = "203.0.113.9";
    private const string Good = "on-iki-harfli-parola";
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);

    private readonly Doubles doubles = new();
    private readonly FakeInvitationStore store = new();
    private readonly FakeWork work = new();
    private readonly Invitation invitation = Invitation.Create(Guid.NewGuid(), "ada@x.test", "Ada", Role.Finans, FakeInvitationStore.HashOf("link"), null, Now);

    public AcceptInvitationHandlerTests() => store.Pending.Add(invitation);

    [Fact]
    public async Task RateLimited_LooksAtNothingElse_AndRecordsOncePerWindow()
    {
        doubles.Attempt = new IpAttempt(Limited: true, FirstInWindow: true);
        (await AcceptAsync("link", Good)).Value.ShouldBe(InvitationAnswer.RateLimited);
        doubles.Attempt = new IpAttempt(Limited: true, FirstInWindow: false);
        (await AcceptAsync("link", Good)).Value.ShouldBe(InvitationAnswer.RateLimited);

        doubles.Security.ShouldHaveSingleItem().ShouldBe(new SecurityEvent(SecurityEventType.IpRateLimited, Now, Ip, Detail: "invitation"));
        doubles.Hashed.ShouldBe(0);
        store.Pending.ShouldHaveSingleItem();
    }

    /// <summary>A bad password with a bad link must not say more than the link alone.</summary>
    [Fact]
    public async Task InvalidLink_IsToldBeforeThePassword()
    {
        (await AcceptAsync("baska", "kisa")).Value.ShouldBe(InvitationAnswer.Invalid);
        (await AcceptAsync(null, Good)).Value.ShouldBe(InvitationAnswer.Invalid);
        doubles.Hashed.ShouldBe(0);
    }

    [Fact]
    public async Task BadPassword_IsToldBeforeTheEmail()
    {
        doubles.EmailTaken = true;

        (await AcceptAsync("link", "kisa")).Error!.Fields.ShouldBe(new Dictionary<string, string> { ["password"] = FieldReason.TooShort });
        work.Events.ShouldBeEmpty();
    }

    [Fact]
    public async Task EmailTaken_IsASuccessValue_SoItsEventStays()
    {
        doubles.EmailTaken = true;

        (await AcceptAsync("link", Good)).Value.ShouldBe(InvitationAnswer.Unusable);

        work.Events.ShouldHaveSingleItem().ShouldBe(new BusinessEvent(
            BusinessEventType.InvitationEmailRefused, Now, invitation.OrganizationId, null, $"invitation={invitation.Id} actor=invitee"));
        store.Accepted.ShouldBeEmpty();
        store.Pending.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Accept_MakesTheUserOfTheInvitation()
    {
        (await AcceptAsync("link", Good)).Value.ShouldBe(InvitationAnswer.Ok);

        var user = store.Accepted.ShouldHaveSingleItem();
        (user.OrganizationId, user.Email, user.DisplayName, user.Role, user.PasswordHash)
            .ShouldBe((invitation.OrganizationId, "ada@x.test", "Ada", Role.Finans, "hash-of-password"));
        store.Pending.ShouldBeEmpty();
        work.Events.ShouldHaveSingleItem().Detail.ShouldBe($"invitation={invitation.Id} actor=invitee user={user.Id}");
    }

    [Fact]
    public async Task LostRace_IsAnInvalidLink()
    {
        work.Conflict = true;

        (await AcceptAsync("link", Good)).Value.ShouldBe(InvitationAnswer.Invalid);
    }

    private Task<Result<InvitationAnswer>> AcceptAsync(string? token, string? password)
    {
        var clock = new FakeTimeProvider(Now);
        return new AcceptInvitationHandler(clock, new InvitationGate(clock, doubles, doubles, work), work, store, doubles, doubles, work)
            .Handle(new AcceptInvitationCommand(token, password, Ip), TestContext.Current.CancellationToken).AsTask();
    }

    private sealed class Doubles : IInvitationThrottle, ISecurityEventLog, IUserDirectory, IPasswordHashing
    {
        public IpAttempt Attempt { get; set; } = new(false, false);

        public bool EmailTaken { get; set; }

        public int Hashed { get; private set; }

        public List<SecurityEvent> Security { get; } = [];

        public Task<IpAttempt> RegisterInvitationAttemptAsync(string ip, DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(Attempt);

        public void Add(SecurityEvent securityEvent) => Security.Add(securityEvent);

        public string Hash(string password)
        {
            Hashed++;
            return "hash-of-password";
        }

        public Task<User?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken) =>
            Task.FromResult(EmailTaken ? User.Create(Guid.NewGuid(), normalizedEmail, "Başkası", Role.Satis, "h") : null);

        public Task<User?> FindByIdAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<User>> ListAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<User?> FindAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
