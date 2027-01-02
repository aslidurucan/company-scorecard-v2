using Microsoft.Extensions.Time.Testing;
using Scorecard.Application.Identity;
using Scorecard.Domain.Identity;
using Shouldly;

namespace Scorecard.UnitTests;

/// <summary>Spec 0003, Req 6 (AC-1): role order, then the name in Turkish alphabetical order.</summary>
public class ListUsersHandlerTests
{
    [Fact]
    public async Task Sorts_ByRole_ThenTurkishName()
    {
        var organization = Guid.NewGuid();
        User Make(string name, Role role) => User.Create(organization, $"{Guid.NewGuid():N}@x.test", name, role, "hash");
        var directory = new Directory(
        [
            Make("Şule Er", Role.Satis), Make("Ömer Ak", Role.Goruntuleyici), Make("Sena Ay", Role.Satis),
            Make("Çağla Su", Role.Satis), Make("Cem Can", Role.Satis), Make("Oya Kal", Role.Goruntuleyici),
            Make("İlker Tan", Role.Finans), Make("Irmak Öz", Role.Finans), Make("Zeynep Sahip", Role.Sahip),
        ]);

        var rows = await new ListUsersHandler(directory, new FakeInvitationStore(), new FakeTimeProvider()).Handle(new ListUsersQuery(), TestContext.Current.CancellationToken);

        rows.Select(row => (row.Role, row.Name)).ShouldBe(
        [
            ("Sahip", "Zeynep Sahip"),
            ("Satış", "Cem Can"), ("Satış", "Çağla Su"), ("Satış", "Sena Ay"), ("Satış", "Şule Er"),
            ("Finans", "Irmak Öz"), ("Finans", "İlker Tan"),
            ("Görüntüleyici", "Oya Kal"), ("Görüntüleyici", "Ömer Ak"),
        ]);
    }

    /// <summary>Spec 0008, AC-2: pending invitations stand in the same order, with their state; a person in both lists is the user.</summary>
    [Fact]
    public async Task Invitations_AreMixedIn_WithTheirStatus()
    {
        var organization = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
        var store = new FakeInvitationStore();
        store.Pending.Add(Invitation.Create(organization, "b@x.test", "Bora Ak", Role.Satis, "h1", null, now));
        store.Pending.Add(Invitation.Create(organization, "d@x.test", "Deniz Su", Role.Satis, "h2", null, now - Invitation.Lifetime));
        store.Pending.Add(Invitation.Create(organization, "c@x.test", "Cem Can", Role.Satis, "h3", null, now));
        var directory = new Directory([User.Create(organization, "c@x.test", "Cem Can", Role.Satis, "hash"), User.Create(organization, "s@x.test", "Selim", Role.Sahip, "hash")]);

        var rows = await new ListUsersHandler(directory, store, new FakeTimeProvider(now)).Handle(new ListUsersQuery(), TestContext.Current.CancellationToken);

        rows.Select(row => (row.Name, row.Status)).ShouldBe([("Selim", "active"), ("Bora Ak", "invited"), ("Cem Can", "active"), ("Deniz Su", "invite-expired")]);
    }

    /// <summary>Spec 0009, Req 2: a disabled user stays in the list, in place, with the state.</summary>
    [Fact]
    public async Task DisabledUser_KeepsTheirPlace_AsDisabled()
    {
        var organization = Guid.NewGuid();
        var gone = User.Create(organization, "b@x.test", "Bora Ak", Role.Satis, "hash");
        gone.Disable(new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero));
        var directory = new Directory([User.Create(organization, "c@x.test", "Cem Can", Role.Satis, "hash"), gone]);

        var rows = await new ListUsersHandler(directory, new FakeInvitationStore(), new FakeTimeProvider()).Handle(new ListUsersQuery(), TestContext.Current.CancellationToken);

        rows.Select(row => (row.Name, row.Status)).ShouldBe([("Bora Ak", "disabled"), ("Cem Can", "active")]);
    }

    private sealed class Directory(IReadOnlyList<User> users) : IUserDirectory
    {
        public Task<User?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<User?> FindByIdAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<User>> ListAsync(CancellationToken cancellationToken) => Task.FromResult(users);

        public Task<User?> FindAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
