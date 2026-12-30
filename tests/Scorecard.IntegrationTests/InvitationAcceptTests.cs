using System.Net;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0008, AC-3, AC-4 and AC-6: opening a link and setting the password, with no session.</summary>
[Trait("Category", "Integration")]
public class InvitationAcceptTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Preview_ShowsOrganizationNameEmailAndRole_AndUsesNothingUp()
    {
        using var client = factory.CreateApiClient();
        var ready = await client.InvitedAsync(await client.TokenAsync("sahip@boreas.test"), "bakan@boreas.test", "finans", "Bakan Kişi");

        for (var i = 0; i < 2; i++)
        {
            (await client.PreviewAsync(ready.Token).ReadAsync<InvitationsApi.Preview>())
                .ShouldBe(new InvitationsApi.Preview("Boreas Mühendislik", "Bakan Kişi", "bakan@boreas.test", "Finans"));
        }
    }

    [Theory]
    [InlineData(12, "goruntuleyici", "Görüntüleyici")]
    [InlineData(128, "finans", "Finans")]
    public async Task Accept_ThenSignIn_WithTheInvitedRole(int length, string role, string label)
    {
        using var client = factory.CreateApiClient();
        var email = $"kabul{length}@boreas.test";
        var ready = await client.InvitedAsync(await client.TokenAsync("sahip@boreas.test"), email, role, "Kabul Eden");
        var password = new string('ş', length);

        (await client.AcceptAsync(ready.Token, password).StatusAsync()).ShouldBe(HttpStatusCode.NoContent);

        using var login = await client.LoginAsync(email, password);
        var profile = (await login.SignedInAsync()).Profile;
        (profile.Name, profile.Role, profile.OrganizationName).ShouldBe(("Kabul Eden", label, "Boreas Mühendislik"));
        (await factory.ScalarAsync<long>("SELECT count(*) FROM invitations")).ShouldBe(0);
    }

    [Theory]
    [InlineData(0, "required")]
    [InlineData(11, "too-short")]
    [InlineData(129, "too-long")]
    public async Task Accept_WithABadPassword_IsRefused_AndTheLinkStillWorks(int length, string reason)
    {
        using var client = factory.CreateApiClient();
        var email = $"parola{length}@boreas.test";
        var ready = await client.InvitedAsync(await client.TokenAsync("sahip@boreas.test"), email);

        (await client.AcceptAsync(ready.Token, new string('p', length)).ReadAsync<QuotesApi.Refused>(HttpStatusCode.BadRequest))
            .Errors.ShouldBe(new Dictionary<string, string> { ["password"] = reason });

        (await UsersAsync(email)).ShouldBe(0);
        (await client.AcceptAsync(ready.Token).StatusAsync()).ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Link_IsGoodUntilTheInstantBeforeSevenDays()
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var (inTime, late) = (await client.InvitedAsync(owner, "vaktinde@boreas.test"), await client.InvitedAsync(owner, "gec@boreas.test"));

        factory.Clock.Advance(TimeSpan.FromDays(7) - TimeSpan.FromMilliseconds(1));
        (await client.AcceptAsync(inTime.Token).StatusAsync()).ShouldBe(HttpStatusCode.NoContent);
        factory.Clock.Advance(TimeSpan.FromMilliseconds(1));

        (await client.PreviewAsync(late.Token).StatusAsync()).ShouldBe(HttpStatusCode.NotFound);
        (await client.AcceptAsync(late.Token).StatusAsync()).ShouldBe(HttpStatusCode.NotFound);
        (await UsersAsync("gec@boreas.test")).ShouldBe(0);
    }

    /// <summary>Expired, used, cancelled, renewed and never issued: status, body bytes and headers are equal, whatever the password.</summary>
    [Fact]
    public async Task EveryInvalidLink_GetsTheSameAnswer()
    {
        using var client = factory.CreateApiClient();
        var expired = await client.InvitedAsync(await client.TokenAsync("sahip@boreas.test"), "e1@boreas.test");
        factory.Clock.Advance(TimeSpan.FromDays(7));
        var owner = await client.TokenAsync("sahip@boreas.test");
        var used = await client.InvitedAsync(owner, "e2@boreas.test");
        (await client.AcceptAsync(used.Token).StatusAsync()).ShouldBe(HttpStatusCode.NoContent);
        var cancelled = await client.InvitedAsync(owner, "e3@boreas.test");
        (await client.CancelAsync(owner, cancelled.Id).StatusAsync()).ShouldBe(HttpStatusCode.NoContent);
        var renewed = await client.InvitedAsync(owner, "e4@boreas.test");
        (await client.RenewAsync(owner, renewed.Id).StatusAsync()).ShouldBe(HttpStatusCode.OK);
        string?[] links = [expired.Token, used.Token, cancelled.Token, renewed.Token, new string('A', 43), "", null];

        var answers = new List<InvitationsApi.Snapshot>();
        foreach (var (link, index) in links.Select((link, index) => (link, index)))
        {
            using var visitor = factory.CreateApiClient($"198.51.100.{index + 1}"); // its own IP: the limit is another test
            answers.Add(await visitor.PreviewAsync(link).SnapshotAsync());
            answers.Add(await visitor.AcceptAsync(link).SnapshotAsync());
            answers.Add(await visitor.AcceptAsync(link, "kisa").SnapshotAsync());
        }

        answers[0].Status.ShouldBe(HttpStatusCode.NotFound);
        answers[0].Body.ShouldBe("""{"type":"urn:scorecard:invitations:invalid","title":"Bu davet geçerli değil.","status":404}""");
        answers.ShouldAllBe(answer => answer == answers[0]);
    }

    /// <summary>AC-6: the owner learns nothing when inviting; accepting makes no account and names no other organization.</summary>
    [Fact]
    public async Task EmailOfAnotherOrganizationsUser_IsUnusable_AndLeaksNothing()
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var before = await KuzeyUserAsync();

        var taken = await client.InviteAsync(owner, "satis@kuzey.test", "finans", "Aday").SnapshotAsync();
        var free = await client.InviteAsync(owner, "bosta@kuzey.test", "finans", "Aday").SnapshotAsync();
        Shape(taken).ShouldBe(Shape(free));
        var link = System.Text.Json.JsonSerializer.Deserialize<InvitationsApi.Ready>(taken.Body, System.Text.Json.JsonSerializerOptions.Web)!.Token;
        (await client.PreviewAsync(link).ReadAsync<InvitationsApi.Preview>()).OrganizationName.ShouldBe("Boreas Mühendislik");
        var answer = await client.AcceptAsync(link).SnapshotAsync();

        answer.Status.ShouldBe(HttpStatusCode.Conflict);
        answer.Body.ShouldBe("""{"type":"urn:scorecard:invitations:unusable","title":"Bu davet kullanılamıyor.","status":409}""");
        (taken.Body + taken.Headers + answer.Body + answer.Headers).ShouldNotContain("kuzey", Case.Insensitive);
        (await KuzeyUserAsync()).ShouldBe(before);
        (await UsersAsync("satis@kuzey.test")).ShouldBe(1);
        (await factory.ScalarAsync<long>("SELECT count(*) FROM invitations")).ShouldBe(2); // the invitation stays

        // Ids, links and times differ by nature; everything else is equal.
        static (HttpStatusCode, string, string) Shape(InvitationsApi.Snapshot snapshot) =>
            (snapshot.Status, Mask(snapshot.Body), Mask(snapshot.Headers));
        static string Mask(string text) => System.Text.RegularExpressions.Regex.Replace(text, "[0-9a-f-]{36}|[A-Za-z0-9_-]{43}", "*");
    }

    private Task<string> KuzeyUserAsync() => factory.ScalarAsync<string>("SELECT row_to_json(u)::text FROM users u WHERE email = 'satis@kuzey.test'");

    private Task<long> UsersAsync(string email) => factory.ScalarAsync<long>("SELECT count(*) FROM users WHERE email = @e", ("e", email));
}
