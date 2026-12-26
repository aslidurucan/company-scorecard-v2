using System.Net;
using Shouldly;
using Role = Scorecard.Domain.Identity.Role;

namespace Scorecard.IntegrationTests;

/// <summary>
/// Spec 0004, AC-5 and AC-6: another organization's quote, a colleague's quote (for Satış), a missing and a malformed
/// id are one and the same 404 on every endpoint, and nothing changes.
/// </summary>
[Trait("Category", "Integration")]
public class QuoteAccessTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private static readonly string[] Operations = ["read", "edit", "send", "revise"];

    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData("sahip@boreas.test", "sahip@kuzey.test")] // another organization's
    [InlineData("satis@boreas.test", "sahip@kuzey.test")]
    [InlineData("satis@boreas.test", "sahip@boreas.test")] // a colleague's, for Satış
    public async Task UnseenQuote_IsTheSame404AsAMissingOne_AndStaysAsItWas(string user, string ownerOfQuote)
    {
        using var client = factory.CreateApiClient();
        var (token, owner) = (await client.TokenAsync(user), await client.TokenAsync(ownerOfQuote));
        var draft = await client.OpenedAsync(owner);
        var sent = await client.SentAsync(owner);
        var (draftBefore, sentBefore) = (await client.DetailAsync(owner, draft.Id), await client.DetailAsync(owner, sent.Id));

        foreach (var operation in Operations)
        {
            var target = operation == "revise" ? sent : draft;
            var missing = await AnswerAsync(client, token, operation, Guid.NewGuid().ToString(), 1);

            missing.ShouldStartWith("404 ");
            (await AnswerAsync(client, token, operation, target.Id.ToString(), target.Version)).ShouldBe(missing, operation);
            (await AnswerAsync(client, token, operation, target.Id.ToString(), 99)).ShouldBe(missing, operation + ", old version");
            (await AnswerAsync(client, token, operation, "bozuk", 1)).ShouldBe(missing, operation + ", malformed id");
        }

        (await client.DetailAsync(owner, draft.Id)).ShouldBeEquivalentTo(draftBefore);
        (await client.DetailAsync(owner, sent.Id)).ShouldBeEquivalentTo(sentBefore);
    }

    [Fact]
    public async Task AnotherOrganizationsQuotes_AreNotInListTotalOrFilters()
    {
        using var client = factory.CreateApiClient();
        var (boreas, kuzey) = (await client.TokenAsync("sahip@boreas.test"), await client.TokenAsync("satis@kuzey.test"));
        await client.OpenedAsync(kuzey);
        var kuzeyOwner = await factory.UserIdAsync("satis@kuzey.test");

        var list = await client.ListedAsync(boreas);
        var filtered = await client.ListedAsync(boreas, $"?owner={kuzeyOwner}");
        var owners = await client.GetAsync("/api/quotes/owners", boreas).ReadAsync<QuotesApi.Owners>();

        (list.Total, list.Count, list.Items.Count, filtered.Matching).ShouldBe(("0.00", 0, 0, 0));
        owners.Filter.ShouldBeEmpty();
        owners.Selectable.Select(owner => owner.Id).ShouldNotContain(kuzeyOwner);
    }

    /// <summary>Two Satış users: each sees its own; Sahip and Finans see both; only Satış's own name reaches it.</summary>
    [Fact]
    public async Task Ownership_DecidesWhatEachRoleSees()
    {
        var mert = await factory.AddUserAsync("mert@boreas.test", "Mert Kaya", Role.Satis);
        var derya = await factory.UserIdAsync("satis@boreas.test");
        using var client = factory.CreateApiClient();
        var (tokenDerya, tokenMert) = (await client.TokenAsync("satis@boreas.test"), await client.TokenAsync("mert@boreas.test"));
        await client.OpenedAsync(tokenDerya, new QuotesApi.Form { Title = "Derya'nın" });
        var ofMert = await client.OpenedAsync(tokenMert, new QuotesApi.Form { Title = "Mert'in" });

        (await client.ListedAsync(tokenDerya)).Items.Select(row => row.Title).ShouldBe(["Derya'nın"]);
        (await client.ListedAsync(tokenDerya, $"?owner={mert}")).Items.ShouldBeEmpty();
        (await client.ListedAsync(tokenMert)).Items.Select(row => row.Title).ShouldBe(["Mert'in"]);
        foreach (var email in new[] { "sahip@boreas.test", "finans@boreas.test" })
        {
            var token = await client.TokenAsync(email);
            (await client.ListedAsync(token)).Items.Select(row => row.Owner).ShouldBe(["Mert Kaya", "Derya Akın"]);
            (await client.DetailAsync(token, ofMert.Id)).Actions.ShouldBe(email.StartsWith("sahip", StringComparison.Ordinal) ? ["edit", "send"] : []);
        }

        var forDerya = await client.GetAsync("/api/quotes/owners", tokenDerya).ReadAsync<QuotesApi.Owners>();
        forDerya.Selectable.ShouldBe([new QuotesApi.Owner(derya, "Derya Akın")]);
        forDerya.Filter.ShouldBeEmpty();
        var forSahip = await client.GetAsync("/api/quotes/owners", await client.TokenAsync("sahip@boreas.test")).ReadAsync<QuotesApi.Owners>();
        forSahip.Selectable.Select(owner => owner.Name).ShouldBe(["Derya Akın", "Mert Kaya", "Selim Boreas"], ignoreOrder: true);
        forSahip.Selectable[0].Name.ShouldBe("Selim Boreas"); // the form's default owner: themself
        forSahip.Filter.Select(owner => owner.Name).ShouldBe(["Derya Akın", "Mert Kaya"], ignoreOrder: true);
        var forFinans = await client.GetAsync("/api/quotes/owners", await client.TokenAsync("finans@boreas.test")).ReadAsync<QuotesApi.Owners>();
        forFinans.Selectable.ShouldBeEmpty();
    }

    [Fact]
    public async Task Owner_IsChosenByTheRules()
    {
        using var client = factory.CreateApiClient();
        var (sahip, satis) = (await client.TokenAsync("sahip@boreas.test"), await client.TokenAsync("satis@boreas.test"));
        var (sahipId, satisId, finansId, kuzeyId) = (
            await factory.UserIdAsync("sahip@boreas.test"), await factory.UserIdAsync("satis@boreas.test"),
            await factory.UserIdAsync("finans@boreas.test"), await factory.UserIdAsync("satis@kuzey.test"));

        (await client.DetailAsync(sahip, (await client.OpenedAsync(sahip)).Id)).OwnerId.ShouldBe(sahipId);
        var given = await client.OpenedAsync(sahip, new QuotesApi.Form { OwnerId = satisId.ToString() });
        (await client.DetailAsync(satis, given.Id)).OwnerId.ShouldBe(satisId);
        foreach (var (token, owner) in new[] { (sahip, finansId), (sahip, kuzeyId), (satis, sahipId) })
        {
            (await client.OpenAsync(token, new QuotesApi.Form { OwnerId = owner.ToString() }).ReadAsync<QuotesApi.Refused>(HttpStatusCode.BadRequest))
                .Errors.ShouldBe(new Dictionary<string, string> { ["owner"] = "unknown" });
        }

        // Sahip takes the draft back: Satış no longer sees it.
        await client.EditAsync(sahip, given.Id, given.Version, new QuotesApi.Form { OwnerId = sahipId.ToString() }).ReadAsync<QuotesApi.Saved>();
        using var gone = await client.GetAsync($"/api/quotes/{given.Id}", satis);
        gone.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Refusals_AreRecorded()
    {
        const string ip = "203.0.113.77";
        using var client = factory.CreateApiClient(ip);
        var (sahip, satis, finans) = (await client.TokenAsync("sahip@boreas.test"), await client.TokenAsync("satis@boreas.test"), await client.TokenAsync("finans@boreas.test"));
        var quote = await client.OpenedAsync(sahip);

        await AnswerAsync(client, satis, "send", quote.Id.ToString(), quote.Version);
        await AnswerAsync(client, finans, "send", quote.Id.ToString(), quote.Version);

        foreach (var (type, email) in new[] { ("RecordNotFound", "satis@boreas.test"), ("AccessDenied", "finans@boreas.test") })
        {
            (await factory.ScalarAsync<long>(
                "SELECT count(*) FROM event_log WHERE ip = @ip AND type = @type AND user_id = @user AND detail LIKE '%quotes.write%' AND detail LIKE @quote",
                ("ip", ip), ("type", type), ("user", await factory.UserIdAsync(email)), ("quote", $"%{quote.Id}%"))).ShouldBe(1, type);
        }
    }

    /// <summary>Status, headers and body as one text, so equal answers are byte-equal.</summary>
    private static async Task<string> AnswerAsync(HttpClient client, string token, string operation, string id, int version)
    {
        var form = new QuotesApi.Form { Version = version, Amount = "0", Note = null }; // bad fields: they must not show
        using var response = await (operation switch
        {
            "read" => client.GetAsync($"/api/quotes/{id}", token),
            "edit" => client.SendJsonAsync(HttpMethod.Put, $"/api/quotes/{id}/draft", form, token),
            "send" => client.SendJsonAsync(HttpMethod.Post, $"/api/quotes/{id}/send", new { version }, token),
            _ => client.SendJsonAsync(HttpMethod.Post, $"/api/quotes/{id}/revisions", form, token),
        });
        var headers = string.Join('\n', response.Headers.Concat(response.Content.Headers)
            .Where(header => header.Key != "Date")
            .OrderBy(header => header.Key, StringComparer.Ordinal)
            .Select(header => $"{header.Key}: {string.Join(',', header.Value)}"));
        return $"{(int)response.StatusCode} \n{headers}\n{await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}";
    }
}
