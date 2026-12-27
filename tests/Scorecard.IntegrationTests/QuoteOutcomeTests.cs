using System.Net;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0006, AC-1, AC-2 and AC-14: closing a quote through the API, and that a closed one stays closed.</summary>
[Trait("Category", "Integration")]
public class QuoteOutcomeTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private const string InvalidState = "urn:scorecard:quotes:invalid-state";
    private const string Stale = "urn:scorecard:quotes:stale";

    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    /// <summary>Req 1's table, by the state the quote is in; what is offered is what works.</summary>
    [Theory]
    [InlineData("TASLAK", new[] { "abandon" })]
    [InlineData("GONDERILDI", new[] { "win", "lose", "abandon" })]
    [InlineData("REVIZYONDA", new[] { "lose", "abandon" })]
    public async Task BR2_OpenQuote_ClosesOnlyAsTheTableSays(string status, string[] allowed)
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        foreach (var outcome in new[] { "win", "lose", "abandon" })
        {
            var quote = await InStatusAsync(client, token, status);
            (await client.DetailAsync(token, quote.Id)).Outcomes.ShouldBe(allowed);
            var before = await factory.SnapshotAsync();

            using var response = await RunAsync(client, token, outcome, quote);

            if (allowed.Contains(outcome))
            {
                response.StatusCode.ShouldBe(HttpStatusCode.OK, outcome);
                var closed = await client.DetailAsync(token, quote.Id);
                closed.Status.ShouldBe(outcome switch { "win" => "KAZANILDI", "lose" => "KAYBEDILDI", _ => "VAZGECILDI" });
                (closed.Version, closed.ClosedOn, closed.Actions.Count, closed.Outcomes.Count).ShouldBe((quote.Version + 1, new DateOnly(2026, 12, 20), 0, 0));
            }
            else
            {
                response.StatusCode.ShouldBe(HttpStatusCode.Conflict, outcome);
                (await response.ProblemAsync()).Type.ShouldBe(InvalidState);
                (await factory.SnapshotAsync()).ShouldBe(before, outcome);
            }
        }
    }

    [Theory]
    [InlineData("KAZANILDI")]
    [InlineData("KAYBEDILDI")]
    [InlineData("VAZGECILDI")]
    public async Task BR2_ClosedQuote_AcceptsNothing(string status)
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var quote = await InStatusAsync(client, token, status);
        var before = await factory.SnapshotAsync();

        foreach (var operation in new[] { "win", "preview", "lose", "abandon", "edit", "send", "revise" })
        {
            (await RunAsync(client, token, operation, quote).ReadAsync<QuotesApi.Refused>(HttpStatusCode.Conflict)).Type.ShouldBe(InvalidState, operation);
        }

        (await factory.SnapshotAsync()).ShouldBe(before);
    }

    [Fact]
    public async Task BR4_ReasonAndNote_AreChecked_AndShownAfterwards()
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var quote = await client.SentAsync(token);
        var before = await factory.SnapshotAsync();

        foreach (var (reason, note, errors) in new[]
                 {
                     (null, null, new Dictionary<string, string> { ["reason"] = "required" }),
                     ("PAHALI", null, new Dictionary<string, string> { ["reason"] = "invalid" }),
                     ("FIYAT", new string('n', 501), new Dictionary<string, string> { ["note"] = "too-long" }),
                 })
        {
            (await client.LoseAsync(token, quote.Id, quote.Version, reason, note).ReadAsync<QuotesApi.Refused>(HttpStatusCode.BadRequest)).Errors.ShouldBe(errors);
        }

        (await client.AbandonAsync(token, quote.Id, quote.Version, new string('n', 501)).ReadAsync<QuotesApi.Refused>(HttpStatusCode.BadRequest))
            .Errors.ShouldBe(new Dictionary<string, string> { ["note"] = "too-long" });
        (await factory.SnapshotAsync()).ShouldBe(before);

        await client.LoseAsync(token, quote.Id, quote.Version, "RAKIP", "  daha ucuzdu ").ReadAsync<QuotesApi.Saved>();
        var lost = await client.DetailAsync(token, quote.Id);
        (lost.LossReason, lost.ClosingNote, lost.Job).ShouldBe(("RAKIP", "daha ucuzdu", null));
    }

    [Theory]
    [InlineData("win")]
    [InlineData("preview")]
    [InlineData("lose")]
    [InlineData("abandon")]
    public async Task OldVersion_IsRefusedAndWritesNothing(string operation)
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var old = await client.SentAsync(token);
        var revised = await client.ReviseAsync(token, old.Id, old.Version).ReadAsync<QuotesApi.Saved>();
        await client.MarkSentAsync(token, old.Id, revised.Version).ReadAsync<QuotesApi.Saved>(); // sent again: only the version is old
        var before = await factory.SnapshotAsync();

        (await RunAsync(client, token, operation, old).ReadAsync<QuotesApi.Refused>(HttpStatusCode.Conflict)).Type.ShouldBe(Stale);

        (await factory.SnapshotAsync()).ShouldBe(before);
    }

    [Theory]
    [InlineData("win", "lose")]
    [InlineData("win", "revise")]
    [InlineData("lose", "abandon")]
    public async Task TwoAtOnce_OneWinsTheOtherIsStale(string first, string second)
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var quote = await client.SentAsync(token);

        var responses = await factory.RaceAsync(
            quote.Id, () => RunAsync(client, token, first, quote), () => RunAsync(client, token, second, quote));

        responses.Select(response => (int)response.StatusCode).Order().ShouldBe([200, 409]);
        (await responses.Single(response => !response.IsSuccessStatusCode).ProblemAsync()).Type.ShouldBe(Stale);
        var after = await client.DetailAsync(token, quote.Id);
        after.Version.ShouldBe(quote.Version + 1);
        (await factory.ScalarAsync<long>("SELECT count(*) FROM jobs")).ShouldBe(after.Status == "KAZANILDI" ? 1 : 0);
    }

    private static async Task<QuotesApi.Saved> InStatusAsync(HttpClient client, string token, string status)
    {
        switch (status)
        {
            case "TASLAK":
                return await client.OpenedAsync(token);
            case "GONDERILDI":
                return await client.SentAsync(token);
            case "REVIZYONDA":
                var sent = await client.SentAsync(token);
                return await client.ReviseAsync(token, sent.Id, sent.Version).ReadAsync<QuotesApi.Saved>();
            case "KAZANILDI":
                var won = await client.WonAsync(token);
                return new QuotesApi.Saved(won.Id, won.Number, won.Version);
            case "KAYBEDILDI":
                return await client.LostAsync(token);
            default:
                return await client.AbandonedAsync(token);
        }
    }

    private static Task<HttpResponseMessage> RunAsync(HttpClient client, string token, string operation, QuotesApi.Saved quote) => operation switch
    {
        "win" => client.WinAsync(token, quote.Id, quote.Version),
        "preview" => client.PreviewAsync(token, quote.Id, quote.Version),
        "lose" => client.LoseAsync(token, quote.Id, quote.Version),
        "abandon" => client.AbandonAsync(token, quote.Id, quote.Version),
        "edit" => client.EditAsync(token, quote.Id, quote.Version, new QuotesApi.Form()),
        "send" => client.MarkSentAsync(token, quote.Id, quote.Version),
        _ => client.ReviseAsync(token, quote.Id, quote.Version),
    };
}
