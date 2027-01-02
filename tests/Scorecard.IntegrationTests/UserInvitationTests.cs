using System.Net;
using Scorecard.Domain.Identity;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0009, AC-5: an owner who leaves takes the links they made with them, and no one else's.</summary>
[Trait("Category", "Integration")]
public class UserInvitationTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LeavingOwner_TheirPresentLinksEnd_TheOthersStay(bool disable)
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var ece = await factory.NewUserAsync(Role.Sahip, "Ece Su");
        var eceToken = await client.TokenAsync(ece.Email);
        var hers = await client.InvitedAsync(eceToken, "onun@boreas.test");
        var renewedByHer = await client.RenewAsync(eceToken, (await client.InvitedAsync(owner, "onun.yeniledigi@boreas.test")).Id).ReadAsync<InvitationsApi.Ready>();
        var his = await client.InvitedAsync(owner, $"baskasinin.{disable}@boreas.test"); // accepted below: an account of its own per case
        var renewedByHim = await client.RenewAsync(owner, (await client.InvitedAsync(eceToken, "baskasinin.yeniledigi@boreas.test")).Id).ReadAsync<InvitationsApi.Ready>();

        (await (disable ? client.DisableAsync(owner, ece.Id, 0) : client.ChangeRoleAsync(owner, ece.Id, "satis", 0)).StatusAsync()).ShouldBe(HttpStatusCode.OK);

        await ShouldBeAsync(HttpStatusCode.NotFound, hers, renewedByHer);
        await ShouldBeAsync(HttpStatusCode.OK, his, renewedByHim);
        (await client.UserRowsAsync(owner)).Where(row => row.Status == "invited").Select(row => row.Id).ShouldBe([his.Id, renewedByHim.Id], ignoreOrder: true);

        if (disable)
        {
            (await client.EnableAsync(owner, ece.Id, 1).StatusAsync()).ShouldBe(HttpStatusCode.OK);
            await ShouldBeAsync(HttpStatusCode.NotFound, hers, renewedByHer);
        }

        (await client.AcceptAsync(his.Token).StatusAsync()).ShouldBe(HttpStatusCode.NoContent);

        async Task ShouldBeAsync(HttpStatusCode status, params InvitationsApi.Ready[] links)
        {
            foreach (var link in links)
            {
                (await client.PreviewAsync(link.Token).StatusAsync()).ShouldBe(status);
            }
        }
    }

    /// <summary>The operator's link has no owner behind it: no one's leaving ends it, until an owner renews it.</summary>
    [Fact]
    public async Task OperatorsLink_StaysWhenAnOwnerLeaves()
    {
        using var client = factory.CreateApiClient();
        var run = await OperatorCommandTests.RunAsync(factory, "open-organization", "--name", "Kalan Kurum", "--owner-name", "Ayşe Şahin", "--owner-email", "ayse@kalan.test");
        (await factory.ScalarAsync<long>("SELECT count(*) FROM invitations WHERE organization_id = @o AND issued_by_user_id IS NULL", ("o", run.OrganizationId))).ShouldBe(1);
        var owner = await client.TokenAsync("sahip@boreas.test");
        var ece = await factory.NewUserAsync(Role.Sahip, "Ece Su");
        // The same in the leaving owner's own organization: a link without an issuer.
        var beside = await client.InvitedAsync(owner, "isletmecinin@boreas.test");
        await factory.ExecuteAsync("UPDATE invitations SET issued_by_user_id = NULL WHERE id = @id", ("id", beside.Id));

        (await client.DisableAsync(owner, ece.Id, 0).StatusAsync()).ShouldBe(HttpStatusCode.OK);

        (await client.PreviewAsync(run.Token).StatusAsync()).ShouldBe(HttpStatusCode.OK);
        (await client.PreviewAsync(beside.Token).StatusAsync()).ShouldBe(HttpStatusCode.OK);
    }

    /// <summary>Another owner stays one: a role change that keeps nothing of ownership is the only trigger.</summary>
    [Fact]
    public async Task BecomingAnOwner_KeepsEveryLink()
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var his = await client.InvitedAsync(owner, "kalan@boreas.test");
        var derya = await factory.NewUserAsync();

        (await client.ChangeRoleAsync(owner, derya.Id, "sahip", 0).StatusAsync()).ShouldBe(HttpStatusCode.OK);

        (await client.PreviewAsync(his.Token).StatusAsync()).ShouldBe(HttpStatusCode.OK);
        (await client.InviteAsync(await client.TokenAsync(derya.Email), "yeni.sahipten@boreas.test").StatusAsync()).ShouldBe(HttpStatusCode.Created);
    }
}
