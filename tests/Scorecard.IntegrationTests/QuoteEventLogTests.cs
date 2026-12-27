using System.Net;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0004, AC-13 (BR-21): every change leaves its event, in the same transaction, without content.</summary>
[Trait("Category", "Integration")]
public class QuoteEventLogTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task EveryChange_IsRecordedWithIdsAndStatesOnly()
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var form = new QuotesApi.Form { CustomerTitle = "Gizli Müşteri", Title = "Gizli Başlık", Amount = "777333.11", Note = "Gizli Not" };
        var quote = await client.OpenedAsync(token, form);
        quote = await client.EditAsync(token, quote.Id, quote.Version, form).ReadAsync<QuotesApi.Saved>();
        quote = await client.MarkSentAsync(token, quote.Id, quote.Version).ReadAsync<QuotesApi.Saved>();
        quote = await client.ReviseAsync(token, quote.Id, quote.Version, "777333.22", "Gizli Not").ReadAsync<QuotesApi.Saved>();
        quote = await client.ReviseAsync(token, quote.Id, quote.Version, "777333.22", "Gizli Not").ReadAsync<QuotesApi.Saved>();
        await client.MarkSentAsync(token, quote.Id, quote.Version).ReadAsync<QuotesApi.Saved>();

        var events = await factory.ScalarAsync<string>(
            "SELECT string_agg(type || '|' || detail, E'\\n' ORDER BY id) FROM event_log WHERE detail LIKE @d", ("d", $"quote={quote.Id}%"));

        events.Split('\n').ShouldBe(
        [
            $"QuoteOpened|quote={quote.Id}",
            $"QuoteDraftEdited|quote={quote.Id}",
            $"QuoteStatusChanged|quote={quote.Id};from=TASLAK;to=GONDERILDI",
            $"QuoteRevised|quote={quote.Id};from=GONDERILDI;to=REVIZYONDA;revision=1",
            $"QuoteRevised|quote={quote.Id};revision=2",
            $"QuoteStatusChanged|quote={quote.Id};from=REVIZYONDA;to=GONDERILDI",
        ]);
        (await factory.ScalarAsync<long>(
            "SELECT count(*) FROM event_log WHERE type LIKE 'Quote%' AND ip IS NULL AND occurred_at = @now AND user_id = @user "
            + "AND organization_id = (SELECT organization_id FROM users WHERE id = @user) AND detail LIKE @d",
            ("now", ApiFactory.Now), ("user", await factory.UserIdAsync("satis@boreas.test")), ("d", $"quote={quote.Id}%"))).ShouldBe(6);
        (await factory.ScalarAsync<long>(
            "SELECT count(*) FROM event_log e WHERE e::text ILIKE '%gizli%' OR e::text LIKE '%777333%'")).ShouldBe(0);
    }

    /// <summary>Spec 0006, AC-15: every outcome and the job's opening, again without content.</summary>
    [Fact]
    public async Task Outcomes_AreRecordedWithIdsStatesAndReasonOnly()
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var form = new QuotesApi.Form { CustomerTitle = "Saklı Müşteri", Title = "Saklı Başlık", Amount = "777444.11", Note = "Saklı Not" };
        var won = await client.WonAsync(token, form);
        var sent = await client.SentAsync(token, form);
        await client.LoseAsync(token, sent.Id, sent.Version, "ZAMANLAMA", "Saklı Not").ReadAsync<QuotesApi.Saved>();
        var draft = await client.OpenedAsync(token, form);
        await client.AbandonAsync(token, draft.Id, draft.Version, "Saklı Not").ReadAsync<QuotesApi.Saved>();

        foreach (var (id, expected) in new[]
                 {
                     (won.Id, $"QuoteStatusChanged|quote={won.Id};from=GONDERILDI;to=KAZANILDI\nJobOpened|job={won.Job.Id};quote={won.Id}"),
                     (sent.Id, $"QuoteStatusChanged|quote={sent.Id};from=GONDERILDI;to=KAYBEDILDI;reason=ZAMANLAMA"),
                     (draft.Id, $"QuoteStatusChanged|quote={draft.Id};from=TASLAK;to=VAZGECILDI"),
                 })
        {
            (await factory.ScalarAsync<string>(
                "SELECT string_agg(type || '|' || detail, E'\\n' ORDER BY type DESC) FROM event_log WHERE detail LIKE @d AND detail NOT LIKE '%to=GONDERILDI' "
                + "AND type IN ('QuoteStatusChanged', 'JobOpened') AND ip IS NULL AND occurred_at = @now AND user_id = @user "
                + "AND organization_id = (SELECT organization_id FROM users WHERE id = @user)",
                ("d", $"%quote={id}%"), ("now", ApiFactory.Now), ("user", await factory.UserIdAsync("satis@boreas.test")))).ShouldBe(expected);
        }

        (await factory.ScalarAsync<long>("SELECT count(*) FROM event_log e WHERE e::text ILIKE '%saklı%' OR e::text LIKE '%777444%'")).ShouldBe(0);
    }

    [Fact]
    public async Task EventCannotBeWritten_NothingChanges()
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var draft = await client.OpenedAsync(token);
        var sent = await client.SentAsync(token);
        var (draftBefore, sentBefore) = (await client.DetailAsync(token, draft.Id), await client.DetailAsync(token, sent.Id));
        await factory.ExecuteAsync("""
            CREATE FUNCTION test_no_event() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'no event'; END $$;
            CREATE TRIGGER test_no_event BEFORE INSERT ON event_log FOR EACH ROW WHEN (NEW.type LIKE 'Quote%') EXECUTE FUNCTION test_no_event();
            """);
        try
        {
            foreach (var request in new[]
                     {
                         client.OpenAsync(token, new QuotesApi.Form { CustomerTitle = "Yeni" }),
                         client.EditAsync(token, draft.Id, draft.Version, new QuotesApi.Form { Title = "değişti" }),
                         client.MarkSentAsync(token, draft.Id, draft.Version),
                         client.ReviseAsync(token, sent.Id, sent.Version),
                         client.LoseAsync(token, sent.Id, sent.Version),
                         client.AbandonAsync(token, sent.Id, sent.Version),
                     })
            {
                using var response = await request;
                response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
            }
        }
        finally
        {
            await factory.ExecuteAsync("DROP TRIGGER test_no_event ON event_log; DROP FUNCTION test_no_event();");
        }

        (await client.DetailAsync(token, draft.Id)).ShouldBeEquivalentTo(draftBefore);
        (await client.DetailAsync(token, sent.Id)).ShouldBeEquivalentTo(sentBefore);
        (await client.ListedAsync(token)).Count.ShouldBe(2);
        (await factory.ScalarAsync<long>("SELECT count(*) FROM customers")).ShouldBe(1);
    }
}
