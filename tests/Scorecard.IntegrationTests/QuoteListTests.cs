using System.Net;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0004, AC-10 and AC-11: the list, its total and filters, age and expiry.</summary>
[Trait("Category", "Integration")]
public class QuoteListTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task List_51Quotes_ShowsFiftyThenTheLast_TotalCoversAll()
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        for (var i = 1; i <= 51; i++)
        {
            await client.OpenedAsync(token, new QuotesApi.Form { Amount = FormattableString.Invariant($"{i}.01") });
        }

        var first = await client.ListedAsync(token);
        var second = await client.ListedAsync(token, "?before=" + first.Next);

        first.Items.Count.ShouldBe(50);
        first.Items.Concat(second.Items).Select(row => row.Number).ShouldBe(Enumerable.Range(1, 51).Reverse().Select(n => $"TKF-2026-{n:000}"));
        second.Next.ShouldBeNull();
        foreach (var page in new[] { first, second })
        {
            (page.Total, page.Count, page.Matching).ShouldBe(("1326.51", 51, 51)); // 1 + … + 51 = 1326, and 51 × 0.01
        }
    }

    [Fact]
    public async Task List_Empty_IsZero()
    {
        using var client = factory.CreateApiClient();

        var list = await client.ListedAsync(await client.TokenAsync("sahip@boreas.test"));

        (list.Total, list.Count, list.Matching, list.Items.Count, list.Next).ShouldBe(("0.00", 0, 0, 0, null));
    }

    [Fact]
    public async Task List_FiltersCombine_AndTheTotalStays()
    {
        using var client = factory.CreateApiClient();
        var (sahip, satis) = (await client.TokenAsync("sahip@boreas.test"), await client.TokenAsync("satis@boreas.test"));
        var satisId = await factory.UserIdAsync("satis@boreas.test");
        await client.OpenedAsync(sahip, new QuotesApi.Form { Amount = "1" });
        await client.SentAsync(sahip, new QuotesApi.Form { Amount = "2" });
        await client.OpenedAsync(satis, new QuotesApi.Form { Amount = "4" });
        var wanted = await client.SentAsync(satis, new QuotesApi.Form { Amount = "8" });

        var list = await client.ListedAsync(sahip, $"?status=GONDERILDI&owner={satisId}");
        var byStatus = await client.ListedAsync(sahip, "?status=TASLAK");
        var own = await client.ListedAsync(satis);

        var row = list.Items.ShouldHaveSingleItem();
        (row.Id, row.Status, row.Owner, row.Customer, row.Revision, row.Amount).ShouldBe((wanted.Id, "GONDERILDI", "Derya Akın", "İnci Gıda", 0, "8.00"));
        (list.Total, list.Count, list.Matching).ShouldBe(("15.00", 4, 1));
        (byStatus.Total, byStatus.Matching).ShouldBe(("15.00", 2));
        (own.Total, own.Count).ShouldBe(("12.00", 2)); // Satış: its own quotes only
    }

    [Fact]
    public async Task List_TotalUsesTheLastRevision()
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var quote = await client.SentAsync(token);
        await client.ReviseAsync(token, quote.Id, quote.Version, "100.25").ReadAsync<QuotesApi.Saved>();

        var list = await client.ListedAsync(token);

        list.Total.ShouldBe("100.25");
        (list.Items[0].Revision, list.Items[0].Amount).ShouldBe((1, "100.25"));
    }

    [Theory]
    [InlineData("?status=ACIK", "status")]
    [InlineData("?owner=bozuk", "owner")]
    [InlineData("?before=2026", "before")]
    [InlineData("?before=2026-x", "before")]
    public async Task List_UnreadableFilter_Is400(string query, string field)
    {
        using var client = factory.CreateApiClient();

        var refused = await client.GetAsync("/api/quotes" + query, await client.TokenAsync("sahip@boreas.test"))
            .ReadAsync<QuotesApi.Refused>(HttpStatusCode.BadRequest);

        refused.Errors.ShouldBe(new Dictionary<string, string> { [field] = "invalid" });
    }

    [Fact]
    public async Task AgeAndExpiry_TurnAtIstanbulMidnight_RevisionKeepsTheAge()
    {
        factory.Clock.Reset(new DateTimeOffset(2026, 12, 20, 20, 59, 59, TimeSpan.Zero)); // 23:59:59 in Istanbul
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var quote = await client.SentAsync(token, new QuotesApi.Form { ValidUntil = "2026-12-20" });

        var before = (await client.ListedAsync(token)).Items[0];
        factory.Clock.Advance(TimeSpan.FromSeconds(1));
        var after = (await client.ListedAsync(token)).Items[0];
        var detail = await client.DetailAsync(token, quote.Id);
        await client.ReviseAsync(token, quote.Id, quote.Version).ReadAsync<QuotesApi.Saved>();
        var revised = (await client.ListedAsync(token)).Items[0];

        (before.AgeDays, before.Expired).ShouldBe((0, false));
        (after.AgeDays, after.Expired, after.Status).ShouldBe((1, true, "GONDERILDI"));
        (detail.AgeDays, detail.Expired).ShouldBe((1, true));
        (revised.AgeDays, revised.Expired).ShouldBe((1, false));
    }
}
