using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0006, AC-13 (BR-5): this quarter's win rate, by role and whatever the filter.</summary>
[Trait("Category", "Integration")]
public class WinRateTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task BR5_ThisQuarterOnly_AbandonedAreNotInIt()
    {
        using var client = factory.CreateApiClient();
        factory.Clock.Reset(new DateTimeOffset(2026, 9, 30, 20, 59, 59, TimeSpan.Zero)); // Q3's last second in Istanbul
        var token = await client.TokenAsync("satis@boreas.test");
        await client.LostAsync(token, new QuotesApi.Form { ValidUntil = "2027-01-01" });
        factory.Clock.Reset(ApiFactory.Now);
        token = await client.TokenAsync("satis@boreas.test");

        (await client.ListedAsync(token)).Rate.ShouldBe(new QuotesApi.Rate(0, 0, null, null));
        await client.AbandonedAsync(token);
        (await client.ListedAsync(token)).Rate.ShouldBe(new QuotesApi.Rate(0, 0, null, null));
        await client.LostAsync(token, new QuotesApi.Form { Amount = "100" });
        (await client.ListedAsync(token)).Rate.ShouldBe(new QuotesApi.Rate(0, 1, 0, 0));
        await client.WonAsync(token, new QuotesApi.Form { Amount = "900" });
        (await client.ListedAsync(token)).Rate.ShouldBe(new QuotesApi.Rate(1, 1, 50, 90));
    }

    /// <summary>The amount is the last revision's.</summary>
    [Fact]
    public async Task BR5_ByAmount_UsesTheLastRevision()
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var sent = await client.SentAsync(token, new QuotesApi.Form { Amount = "900" });
        var revised = await client.ReviseAsync(token, sent.Id, sent.Version, "100").ReadAsync<QuotesApi.Saved>();
        await client.LoseAsync(token, sent.Id, revised.Version).ReadAsync<QuotesApi.Saved>();
        await client.WonAsync(token, new QuotesApi.Form { Amount = "100" });

        (await client.ListedAsync(token)).Rate.ShouldBe(new QuotesApi.Rate(1, 1, 50, 50));
    }

    [Fact]
    public async Task Rate_IsTheRolesScope_AndNoFilterChangesIt()
    {
        using var client = factory.CreateApiClient();
        var (sahip, satis, finans, kuzey) = (
            await client.TokenAsync("sahip@boreas.test"), await client.TokenAsync("satis@boreas.test"),
            await client.TokenAsync("finans@boreas.test"), await client.TokenAsync("sahip@kuzey.test"));
        await client.WonAsync(satis, new QuotesApi.Form { Amount = "10" });
        await client.LostAsync(sahip, new QuotesApi.Form { Amount = "10" });
        await client.LostAsync(sahip, new QuotesApi.Form { Amount = "10" });
        await client.LostAsync(kuzey);
        var satisId = await factory.UserIdAsync("satis@boreas.test");

        (await client.ListedAsync(satis)).Rate.ShouldBe(new QuotesApi.Rate(1, 0, 100, 100));
        foreach (var token in new[] { sahip, finans })
        {
            foreach (var query in new[] { "", "?status=TASLAK", "?status=KAZANILDI&period=2026-Q3", $"?owner={satisId}" })
            {
                (await client.ListedAsync(token, query)).Rate.ShouldBe(new QuotesApi.Rate(1, 2, 33, 33), query);
            }
        }
    }
}
