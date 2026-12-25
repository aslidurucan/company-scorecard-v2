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

        var rows = await new ListUsersHandler(directory).Handle(new ListUsersQuery(), TestContext.Current.CancellationToken);

        rows.Select(row => (row.Role, row.Name)).ShouldBe(
        [
            ("Sahip", "Zeynep Sahip"),
            ("Satış", "Cem Can"), ("Satış", "Çağla Su"), ("Satış", "Sena Ay"), ("Satış", "Şule Er"),
            ("Finans", "Irmak Öz"), ("Finans", "İlker Tan"),
            ("Görüntüleyici", "Oya Kal"), ("Görüntüleyici", "Ömer Ak"),
        ]);
    }

    private sealed class Directory(IReadOnlyList<User> users) : IUserDirectory
    {
        public Task<User?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<User?> FindByIdAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<User>> ListAsync(CancellationToken cancellationToken) => Task.FromResult(users);

        public Task<User?> FindAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
