using System.Net;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0008, AC-2 and AC-5: inviting, renewing and cancelling over HTTP. Each test invites its own e-mails.</summary>
[Trait("Category", "Integration")]
public class InvitationTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private const string Validation = "urn:scorecard:validation";

    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData("sahip", "Sahip")]
    [InlineData("satis", "Satış")]
    [InlineData("finans", "Finans")]
    [InlineData("goruntuleyici", "Görüntüleyici")]
    public async Task Invite_EveryRole_IsListedAsInvited_AndCannotSignInYet(string role, string label)
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");

        var ready = await client.InvitedAsync(owner, $" Yeni.{role}@Boreas.Test ", role, "  Zeynep Ünal ");

        ready.Token.Length.ShouldBe(43);
        ready.ExpiresAt.ShouldBe(ApiFactory.Now + TimeSpan.FromDays(7));
        var email = $"yeni.{role}@boreas.test";
        (await client.UserRowsAsync(owner)).Single(row => row.Id == ready.Id)
            .ShouldBe(new InvitationsApi.ListRow(ready.Id, "Zeynep Ünal", email, label, "invited"));
        (await client.InvitationAsync(owner, ready.Id))
            .ShouldBe(new InvitationsApi.Detail(ready.Id, "Zeynep Ünal", email, label, "Boreas Mühendislik", "invited", ready.ExpiresAt));
        (await client.LoginAsync(email, InvitationsApi.Password).StatusAsync()).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("", "ad@boreas.test", "satis", "name", "required")]
    [InlineData("   ", "ad@boreas.test", "satis", "name", "required")]
    [InlineData(null, "ad@boreas.test", "satis", "name", "required")]
    [InlineData("Ad", "", "satis", "email", "required")]
    [InlineData("Ad", "ad.boreas.test", "satis", "email", "invalid")]
    [InlineData("Ad", "a d@boreas.test", "satis", "email", "invalid")]
    [InlineData("Ad", "ad@boreas.test", "", "role", "required")]
    [InlineData("Ad", "ad@boreas.test", "yonetici", "role", "unknown")]
    [InlineData("Ad", "ad@boreas.test", "Sahip", "role", "unknown")]
    public async Task Invite_WithAnInvalidField_IsRefused(string? name, string email, string role, string field, string reason)
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");

        var refused = await client.InviteAsync(owner, email, role, name).ReadAsync<QuotesApi.Refused>(HttpStatusCode.BadRequest);

        refused.Type.ShouldBe(Validation);
        refused.Errors.ShouldBe(new Dictionary<string, string> { [field] = reason });
        (await CountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task Invite_NameLimit_200Accepted_201Refused()
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");

        (await client.InviteAsync(owner, "uzun@boreas.test", name: new string('ğ', 201)).ReadAsync<QuotesApi.Refused>(HttpStatusCode.BadRequest))
            .Errors.ShouldBe(new Dictionary<string, string> { ["name"] = "too-long" });
        await client.InvitedAsync(owner, "uzun@boreas.test", name: new string('ğ', 200));
    }

    [Fact]
    public async Task Invite_AUserOrAPendingInvitation_IsRefusedInAnyCase()
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        await client.InvitedAsync(owner, "bekleyen@boreas.test");

        await ShouldBeRefusedAsync("FINANS@Boreas.test", "already-member");
        await ShouldBeRefusedAsync("Bekleyen@BOREAS.test", "already-invited");
        factory.Clock.Advance(TimeSpan.FromDays(7)); // expired, still pending
        owner = await client.TokenAsync("sahip@boreas.test");
        await ShouldBeRefusedAsync("bekleyen@boreas.test", "already-invited");
        (await CountAsync()).ShouldBe(1);

        async Task ShouldBeRefusedAsync(string email, string reason) =>
            (await client.InviteAsync(owner, email).ReadAsync<QuotesApi.Refused>(HttpStatusCode.BadRequest))
                .Errors.ShouldBe(new Dictionary<string, string> { ["email"] = reason });
    }

    [Fact]
    public async Task Renew_OldLinkStops_NewOneLastsSevenDays()
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var first = await client.InvitedAsync(owner, "yenilenen@boreas.test");
        factory.Clock.Advance(TimeSpan.FromMinutes(5));

        var second = await client.RenewAsync(owner, first.Id).ReadAsync<InvitationsApi.Ready>();

        second.Id.ShouldBe(first.Id);
        second.ExpiresAt.ShouldBe(ApiFactory.Now + TimeSpan.FromMinutes(5) + TimeSpan.FromDays(7));
        (await client.PreviewAsync(first.Token).StatusAsync()).ShouldBe(HttpStatusCode.NotFound);
        (await client.PreviewAsync(second.Token).StatusAsync()).ShouldBe(HttpStatusCode.OK);
        factory.Clock.Advance(TimeSpan.FromDays(7) - TimeSpan.FromMilliseconds(1));
        (await client.AcceptAsync(second.Token).StatusAsync()).ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Renew_AnExpiredInvitation_WorksAgain()
    {
        using var client = factory.CreateApiClient();
        var first = await client.InvitedAsync(await client.TokenAsync("sahip@boreas.test"), "gecikmis@boreas.test");
        factory.Clock.Advance(TimeSpan.FromDays(10));
        var owner = await client.TokenAsync("sahip@boreas.test");
        (await client.UserRowsAsync(owner)).Single(row => row.Id == first.Id).Status.ShouldBe("invite-expired");
        (await client.InvitationAsync(owner, first.Id)).Status.ShouldBe("invite-expired");

        var second = await client.RenewAsync(owner, first.Id).ReadAsync<InvitationsApi.Ready>();

        (await client.InvitationAsync(owner, first.Id)).Status.ShouldBe("invited");
        (await client.AcceptAsync(second.Token).StatusAsync()).ShouldBe(HttpStatusCode.NoContent);
        var accepted = (await client.UserRowsAsync(owner)).Single(row => row.Email == "gecikmis@boreas.test");
        accepted.Status.ShouldBe("active");
    }

    [Fact]
    public async Task Cancel_LeavesTheList_AndTheEmailCanBeInvitedAgain()
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var first = await client.InvitedAsync(owner, "vazgecilen@boreas.test");

        (await client.CancelAsync(owner, first.Id).StatusAsync()).ShouldBe(HttpStatusCode.NoContent);

        (await client.UserRowsAsync(owner)).ShouldNotContain(row => row.Email == "vazgecilen@boreas.test");
        (await client.GetAsync($"/api/invitations/{first.Id}", owner).StatusAsync()).ShouldBe(HttpStatusCode.NotFound);
        var again = await client.InvitedAsync(owner, "vazgecilen@boreas.test");
        again.Id.ShouldNotBe(first.Id);
        (await client.PreviewAsync(first.Token).StatusAsync()).ShouldBe(HttpStatusCode.NotFound);
    }

    private Task<long> CountAsync() => factory.ScalarAsync<long>("SELECT count(*) FROM invitations");
}
