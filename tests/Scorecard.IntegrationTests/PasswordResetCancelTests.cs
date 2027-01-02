using System.Net;
using Scorecard.Domain.Identity;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0011, AC-6: a link ends with the person's role or access, and with the ownership of whoever made it.</summary>
[Trait("Category", "Integration")]
public class PasswordResetCancelTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RoleOrAccessChange_EndsThePersonsLink_ForGood(bool disable)
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var derya = await factory.NewUserAsync();
        var link = await client.LinkedAsync(owner, derya.Id);

        var changed = await (disable ? client.DisableAsync(owner, derya.Id, 0) : client.ChangeRoleAsync(owner, derya.Id, "finans", 0)).ReadAsync<UsersApi.Detail>();

        changed.PasswordReset.ShouldBeNull();
        (await client.WorksAsync(link)).ShouldBeFalse();
        if (disable)
        {
            (await client.EnableAsync(owner, derya.Id, 1).StatusAsync()).ShouldBe(HttpStatusCode.OK);
            (await client.CompleteResetAsync(link.Token).StatusAsync()).ShouldBe(HttpStatusCode.NotFound);
            (await client.UserAsync(owner, derya.Id)).PasswordReset.ShouldBeNull();
        }
    }

    /// <summary>The same role is no change: the answer still shows the link, and it works.</summary>
    [Fact]
    public async Task SameRole_KeepsTheLink()
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var derya = await factory.NewUserAsync();
        var link = await client.LinkedAsync(owner, derya.Id);

        (await client.ChangeRoleAsync(owner, derya.Id, "satis", 0).ReadAsync<UsersApi.Detail>()).PasswordReset!.ExpiresAt.ShouldBe(link.ExpiresAt);

        (await client.WorksAsync(link)).ShouldBeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LeavingOwner_TheirLinksEnd_AnotherOwnersAndTheOperatorsStay(bool disable)
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var ece = await factory.NewUserAsync(Role.Sahip, "Ece Su");
        var eceToken = await client.TokenAsync(ece.Email);
        var people = new List<Guid>();
        for (var i = 0; i < 4; i++)
        {
            people.Add((await factory.NewUserAsync()).Id);
        }

        var hers = await client.LinkedAsync(eceToken, people[0]);
        var his = await client.LinkedAsync(owner, people[1]);
        await client.LinkedAsync(eceToken, people[2]);
        var replacedByHim = await client.LinkedAsync(owner, people[2]);
        var operators = await client.LinkedAsync(eceToken, people[3]);
        await factory.ExecuteAsync("UPDATE password_resets SET issued_by_user_id = NULL WHERE user_id = @u", ("u", people[3]));

        (await (disable ? client.DisableAsync(owner, ece.Id, 0) : client.ChangeRoleAsync(owner, ece.Id, "satis", 0)).StatusAsync()).ShouldBe(HttpStatusCode.OK);

        (await client.WorksAsync(hers)).ShouldBeFalse();
        (await client.UserAsync(owner, people[0])).PasswordReset.ShouldBeNull();
        foreach (var link in new[] { his, replacedByHim, operators })
        {
            (await client.WorksAsync(link)).ShouldBeTrue();
        }
    }
}
