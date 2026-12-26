using System.Net;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0004, AC-7, AC-8 and AC-9: BR-2 and BR-3 through the API, and BR-3's trigger under it.</summary>
[Trait("Category", "Integration")]
public class QuoteLifecycleTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private const string InvalidState = "urn:scorecard:quotes:invalid-state";

    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task BR3_DraftSendReviseSend_KeepsEveryRevision()
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var quote = await client.SentAsync(token, new QuotesApi.Form { Note = "ilk" });

        var r1 = await client.ReviseAsync(token, quote.Id, quote.Version, "410000.50", "indirim").ReadAsync<QuotesApi.Saved>();
        (await client.DetailAsync(token, quote.Id)).Status.ShouldBe("REVIZYONDA");
        await client.ReviseAsync(token, quote.Id, r1.Version, "400000", "son fiyat").ReadAsync<QuotesApi.Saved>();
        var revised = await client.DetailAsync(token, quote.Id);
        await client.MarkSentAsync(token, quote.Id, revised.Version).ReadAsync<QuotesApi.Saved>();
        var sent = await client.DetailAsync(token, quote.Id);

        revised.Actions.ShouldBe(["send", "revise"]);
        var day = new DateOnly(2026, 12, 20);
        sent.Status.ShouldBe("GONDERILDI");
        sent.Actions.ShouldBe(["revise"]);
        sent.Revisions.ShouldBe(
        [
            new QuotesApi.Revision(2, "400000.00", new DateOnly(2027, 2, 20), "son fiyat", day),
            new QuotesApi.Revision(1, "410000.50", new DateOnly(2027, 2, 20), "indirim", day),
            new QuotesApi.Revision(0, "395000.00", new DateOnly(2027, 1, 20), "ilk", day),
        ]);
        (await client.ListedAsync(token)).Total.ShouldBe("400000.00");
    }

    [Fact]
    public async Task BR3_EditingADraft_ChangesEveryFieldAndKeepsR0()
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var quote = await client.OpenedAsync(token);

        await client.EditAsync(token, quote.Id, quote.Version, new QuotesApi.Form
        {
            CustomerTitle = "Işık Metal", Title = "Yeni başlık", Amount = "12.34", ValidUntil = "2026-12-31", Note = "yeni not",
        }).ReadAsync<QuotesApi.Saved>();
        var detail = await client.DetailAsync(token, quote.Id);

        (detail.Number, detail.Title, detail.Customer, detail.Status).ShouldBe((quote.Number, "Yeni başlık", "Işık Metal", "TASLAK"));
        detail.Revisions.ShouldBe([new QuotesApi.Revision(0, "12.34", new DateOnly(2026, 12, 31), "yeni not", new DateOnly(2026, 12, 20))]);
    }

    [Fact]
    public async Task BR2_RefusedOperations_ChangeNothing()
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var draft = await client.OpenedAsync(token);
        var sent = await client.SentAsync(token);
        var (draftBefore, sentBefore) = (await SnapshotAsync(client, token, draft.Id), await SnapshotAsync(client, token, sent.Id));

        (await client.ReviseAsync(token, draft.Id, draft.Version).ReadAsync<QuotesApi.Refused>(HttpStatusCode.Conflict)).Type.ShouldBe(InvalidState);
        (await client.MarkSentAsync(token, sent.Id, sent.Version).ReadAsync<QuotesApi.Refused>(HttpStatusCode.Conflict)).Type.ShouldBe(InvalidState);
        // A new customer and a bad field: the state is refused first and nothing is left behind.
        (await client.EditAsync(token, sent.Id, sent.Version, new QuotesApi.Form { CustomerTitle = "Başka", Amount = "0" })
            .ReadAsync<QuotesApi.Refused>(HttpStatusCode.Conflict)).Type.ShouldBe(InvalidState);
        (await client.ReviseAsync(token, sent.Id, sent.Version, note: "  ").ReadAsync<QuotesApi.Refused>(HttpStatusCode.BadRequest))
            .Errors.ShouldBe(new Dictionary<string, string> { ["note"] = "required" });

        (await SnapshotAsync(client, token, draft.Id)).ShouldBe(draftBefore);
        (await SnapshotAsync(client, token, sent.Id)).ShouldBe(sentBefore);
        (await factory.ScalarAsync<long>("SELECT count(*) FROM customers")).ShouldBe(1);
    }

    /// <summary>The validity's last day still counts, by Istanbul's midnight.</summary>
    [Fact]
    public async Task BR2_Send_ValidUntilTodayIsAcceptedYesterdayRefused()
    {
        factory.Clock.Reset(new DateTimeOffset(2026, 12, 20, 20, 59, 59, TimeSpan.Zero));
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var form = new QuotesApi.Form { ValidUntil = "2026-12-20" };
        var (inTime, late) = (await client.OpenedAsync(token, form), await client.OpenedAsync(token, form));

        await client.MarkSentAsync(token, inTime.Id, inTime.Version).ReadAsync<QuotesApi.Saved>();
        factory.Clock.Advance(TimeSpan.FromSeconds(1));
        var refused = await client.MarkSentAsync(token, late.Id, late.Version).ReadAsync<QuotesApi.Refused>(HttpStatusCode.BadRequest);

        refused.Errors.ShouldBe(new Dictionary<string, string> { ["validUntil"] = "past" });
        (await client.DetailAsync(token, late.Id)).Status.ShouldBe("TASLAK");
    }

    [Theory]
    [InlineData("UPDATE quote_revisions SET amount = 1")]
    [InlineData("DELETE FROM quote_revisions")]
    [InlineData("TRUNCATE quote_revisions")]
    public async Task BR3_Trigger_RefusesToChangeASentRevision(string sql)
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        await client.SentAsync(token);

        var refused = await Should.ThrowAsync<Npgsql.PostgresException>(() => factory.ExecuteAsync(sql));

        refused.MessageText.ShouldContain("append-only (BR-3)");
        (await factory.ScalarAsync<decimal>("SELECT amount FROM quote_revisions")).ShouldBe(395000m);
    }

    [Fact]
    public async Task BR3_Trigger_RefusesToDeleteADraftsR0()
    {
        using var client = factory.CreateApiClient();
        await client.OpenedAsync(await client.TokenAsync("satis@boreas.test"));

        await Should.ThrowAsync<Npgsql.PostgresException>(() => factory.ExecuteAsync("DELETE FROM quote_revisions"));
    }

    private static async Task<string> SnapshotAsync(HttpClient client, string token, Guid id)
    {
        using var response = await client.GetAsync($"/api/quotes/{id}", token);
        return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }
}
