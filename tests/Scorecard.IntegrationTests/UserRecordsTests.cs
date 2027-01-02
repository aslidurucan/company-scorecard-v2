using System.Net;
using Scorecard.Domain.Identity;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0009, AC-3: a person's quotes and jobs stay theirs, marked, and others can go on with them.</summary>
[Trait("Category", "Integration")]
public class UserRecordsTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private const string Marked = "Derya Akın (devre dışı)";

    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task DisabledOwner_IsMarkedEverywhere_AndGetsNoNewQuote()
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var derya = await factory.NewUserAsync();
        var token = await client.TokenAsync(derya.Email);
        var quote = await client.OpenedAsync(token);
        var won = await client.WonAsync(token);

        (await client.DisableAsync(owner, derya.Id, 0).StatusAsync()).ShouldBe(HttpStatusCode.OK);

        (await client.ListedAsync(owner)).Items.Single(row => row.Id == quote.Id).Owner.ShouldBe(Marked);
        (await client.DetailAsync(owner, quote.Id)).Owner.ShouldBe(Marked);
        (await client.JobsAsync(owner)).Items.Single(row => row.Id == won.Job.Id).Owner.ShouldBe(Marked);
        (await client.JobAsync(owner, won.Job.Id)).Owner.ShouldBe(Marked);
        var owners = await client.GetAsync("/api/quotes/owners", owner).ReadAsync<QuotesApi.Owners>();
        owners.Filter.ShouldContain(new QuotesApi.Owner(derya.Id, Marked));
        owners.Selectable.ShouldNotContain(choice => choice.Id == derya.Id);
        (await client.OpenAsync(owner, new QuotesApi.Form { OwnerId = derya.Id.ToString() }).ReadAsync<QuotesApi.Refused>(HttpStatusCode.BadRequest))
            .Errors!.Keys.ShouldBe(["owner"]);

        (await client.EnableAsync(owner, derya.Id, 1).StatusAsync()).ShouldBe(HttpStatusCode.OK);
        (await client.DetailAsync(owner, quote.Id)).Owner.ShouldBe("Derya Akın");
        (await client.OpenAsync(owner, new QuotesApi.Form { OwnerId = derya.Id.ToString() }).StatusAsync()).ShouldBe(HttpStatusCode.Created);
    }

    /// <summary>The draft is edited without touching who owns it, then sent.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("finans")]
    [InlineData("goruntuleyici")]
    public async Task OwnerWhoCannotBeChosen_KeepsTheDraft_AndAnOwnerGoesOnWithIt(string? newRole)
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var derya = await factory.NewUserAsync();
        var quote = await client.OpenedAsync(await client.TokenAsync(derya.Email));
        (await (newRole is null ? client.DisableAsync(owner, derya.Id, 0) : client.ChangeRoleAsync(owner, derya.Id, newRole, 0)).StatusAsync())
            .ShouldBe(HttpStatusCode.OK);

        var edited = await client.EditAsync(owner, quote.Id, quote.Version, new QuotesApi.Form { Title = "Yeni başlık", OwnerId = derya.Id.ToString() })
            .ReadAsync<QuotesApi.Saved>();
        (await client.MarkSentAsync(owner, quote.Id, edited.Version).StatusAsync()).ShouldBe(HttpStatusCode.OK);

        var detail = await client.DetailAsync(owner, quote.Id);
        (detail.Title, detail.OwnerId, detail.Owner).ShouldBe(("Yeni başlık", derya.Id, newRole is null ? Marked : "Derya Akın"));
    }
}
