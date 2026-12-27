using System.Net;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0006, AC-12: closed quotes leave the open pipeline and are found by state, quarter and owner.</summary>
[Trait("Category", "Integration")]
public class QuoteClosedListTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task ClosedQuotes_LeaveTheOpenListTotalAndCount()
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var open = await client.OpenedAsync(token, new QuotesApi.Form { Amount = "1" });
        var won = await client.WonAsync(token, new QuotesApi.Form { Amount = "2" });
        factory.Clock.Advance(TimeSpan.FromSeconds(1));
        var lost = await client.LostAsync(token, new QuotesApi.Form { Amount = "4" });
        factory.Clock.Advance(TimeSpan.FromSeconds(1));
        var abandoned = await client.AbandonedAsync(token, new QuotesApi.Form { Amount = "8" });

        var list = await client.ListedAsync(token);
        list.Items.Select(row => row.Id).ShouldBe([open.Id]);
        list.Total.ShouldBe("1.00");
        list.Count.ShouldBe(1);
        list.Matching.ShouldBe(1);
        list.HasAny.ShouldBeTrue();

        var closed = await client.ListedAsync(token, "?status=SONUCLANAN");
        closed.Items.Select(row => row.Id).ShouldBe([abandoned.Id, lost.Id, won.Id]); // latest closed first
        (closed.Total, closed.Count, closed.Matching).ShouldBe(("1.00", 1, 3));
        closed.Items.ShouldAllBe(row => row.ClosedOn == new DateOnly(2026, 12, 20) && !row.Expired);
        closed.Items.Select(row => row.Job).ShouldBe([null, null, won.Job]);
        foreach (var (status, id) in new[] { ("KAZANILDI", won.Id), ("KAYBEDILDI", lost.Id), ("VAZGECILDI", abandoned.Id) })
        {
            (await client.ListedAsync(token, $"?status={status}&period=2026-Q4")).Items.Select(row => row.Id).ShouldBe([id]);
        }
    }

    [Fact]
    public async Task HasAny_IsFalseOnlyWithNoQuoteAtAll()
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");

        (await client.ListedAsync(token)).HasAny.ShouldBeFalse();
        await client.AbandonedAsync(token);
        var list = await client.ListedAsync(token);

        (list.HasAny, list.Count, list.Items.Count).ShouldBe((true, 0, 0));
        (await client.ListedAsync(await client.TokenAsync("satis@kuzey.test"))).HasAny.ShouldBeFalse();
    }

    /// <summary>The quarter's first and last instants in Istanbul; the same instants in UTC are an hour count away.</summary>
    [Fact]
    public async Task Period_TurnsAtIstanbulMidnight()
    {
        using var client = factory.CreateApiClient();
        factory.Clock.Reset(new DateTimeOffset(2026, 9, 30, 20, 59, 59, TimeSpan.Zero));
        var token = await client.TokenAsync("satis@boreas.test");
        var lastOfQ3 = await client.AbandonedAsync(token, Valid);
        factory.Clock.Advance(TimeSpan.FromSeconds(1));
        var firstOfQ4 = await client.AbandonedAsync(token, Valid);
        factory.Clock.Reset(new DateTimeOffset(2026, 12, 31, 20, 59, 59, TimeSpan.Zero));
        token = await client.TokenAsync("satis@boreas.test");
        var lastOfQ4 = await client.AbandonedAsync(token, Valid);
        (await client.ListedAsync(token)).Quarters.ShouldBe(["2026-Q4", "2026-Q3", "2026-Q2", "2026-Q1", "2025-Q4", "2025-Q3", "2025-Q2", "2025-Q1"]);
        factory.Clock.Advance(TimeSpan.FromSeconds(1));
        var firstOfQ1 = await client.AbandonedAsync(token, Valid);

        (await IdsAsync("2026-Q3")).ShouldBe([lastOfQ3.Id]);
        (await IdsAsync("2026-Q4")).ShouldBe([lastOfQ4.Id, firstOfQ4.Id]);
        (await IdsAsync("2027-Q1")).ShouldBe([firstOfQ1.Id]);
        (await IdsAsync("")).Count.ShouldBe(4);

        async Task<IReadOnlyList<Guid>> IdsAsync(string period) =>
            [.. (await client.ListedAsync(token, $"?status=SONUCLANAN&period={period}")).Items.Select(row => row.Id)];
    }

    [Fact]
    public async Task StatusPeriodAndOwner_Combine_AndSatisSeesItsOwn()
    {
        using var client = factory.CreateApiClient();
        var (sahip, satis) = (await client.TokenAsync("sahip@boreas.test"), await client.TokenAsync("satis@boreas.test"));
        var ofSahip = await client.LostAsync(sahip);
        var ofSatis = await client.LostAsync(satis);
        await client.AbandonedAsync(satis);
        var satisId = await factory.UserIdAsync("satis@boreas.test");

        (await client.ListedAsync(sahip, $"?status=KAYBEDILDI&period=2026-Q4&owner={satisId}")).Items.Select(row => row.Id).ShouldBe([ofSatis.Id]);
        (await client.ListedAsync(sahip, $"?status=KAYBEDILDI&period=2026-Q3&owner={satisId}")).Matching.ShouldBe(0);
        (await client.ListedAsync(sahip, "?status=KAYBEDILDI")).Matching.ShouldBe(2);
        (await client.ListedAsync(satis, "?status=SONUCLANAN")).Items.Select(row => row.Id).ShouldNotContain(ofSahip.Id);
    }

    [Fact]
    public async Task ClosedList_51Quotes_ClosedAtTheSameInstant_AreAllThere()
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var ids = new List<Guid>();
        for (var i = 0; i < 51; i++)
        {
            ids.Add((await client.AbandonedAsync(token)).Id);
        }

        var first = await client.ListedAsync(token, "?status=VAZGECILDI");
        var second = await client.ListedAsync(token, "?status=VAZGECILDI&before=" + first.Next);

        (first.Items.Count, second.Items.Count, second.Next, first.Matching).ShouldBe((50, 1, null, 51));
        first.Items.Concat(second.Items).Select(row => row.Id).ShouldBe(ids, ignoreOrder: true);
    }

    [Theory]
    [InlineData("?period=2026-Q4", "period")] // open quotes have no closing period
    [InlineData("?status=TASLAK&period=2026-Q4", "period")]
    [InlineData("?status=SONUCLANAN&period=2024-Q4", "period")] // the ninth quarter
    [InlineData("?status=SONUCLANAN&period=2027-Q1", "period")]
    [InlineData("?status=SONUCLANAN&period=9999-Q4", "period")]
    [InlineData("?status=SONUCLANAN&period=0001-Q1", "period")]
    [InlineData("?status=SONUCLANAN&period=2026", "period")]
    [InlineData("?status=SONUCLANAN&before=2026-1", "before")] // the open list's cursor
    [InlineData("?status=SONUCLANAN&before=9999999999999999999-00000000000000000000000000000000", "before")]
    [InlineData("?before=639000000000000000-00000000000000000000000000000000", "before")]
    public async Task UnreadableFilter_Is400(string query, string field)
    {
        using var client = factory.CreateApiClient();

        (await client.GetAsync("/api/quotes" + query, await client.TokenAsync("sahip@boreas.test")).ReadAsync<QuotesApi.Refused>(HttpStatusCode.BadRequest))
            .Errors.ShouldBe(new Dictionary<string, string> { [field] = "invalid" });
    }

    private static QuotesApi.Form Valid => new() { ValidUntil = "2027-06-30" };
}
