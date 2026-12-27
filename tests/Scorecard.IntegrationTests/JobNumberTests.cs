using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0006, AC-9: job numbers per organization, across years, under real concurrency.</summary>
[Trait("Category", "Integration")]
public class JobNumberTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task EachOrganizationCountsItsOwn_AndTheYearDoesNotStartAgain()
    {
        factory.Clock.Reset(new DateTimeOffset(2026, 12, 31, 20, 59, 0, TimeSpan.Zero));
        using var client = factory.CreateApiClient();
        var (boreas, kuzey) = (await client.TokenAsync("satis@boreas.test"), await client.TokenAsync("satis@kuzey.test"));

        (await client.WonAsync(boreas)).Job.Number.ShouldBe("İŞ-001");
        (await client.WonAsync(kuzey)).Job.Number.ShouldBe("İŞ-001");
        factory.Clock.Advance(TimeSpan.FromMinutes(2)); // 2027 in Istanbul
        (await client.WonAsync(boreas, plan: new JobsApi.Plan { FirstMonth = "2027-01" })).Job.Number.ShouldBe("İŞ-002");
    }

    [Fact]
    public async Task After999_FourDigits()
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var first = await client.WonAsync(token);
        await factory.ExecuteAsync("UPDATE jobs SET sequence = 999 WHERE id = @id", ("id", first.Job.Id));

        (await client.WonAsync(token)).Job.Number.ShouldBe("İŞ-1000");
        (await client.JobsAsync(token)).Items.Select(job => job.Number).ShouldBe(["İŞ-1000", "İŞ-999"]);
    }

    /// <summary>All ten read the same next number: every one but the first has to run again.</summary>
    [Fact]
    public async Task TenQuotesWonAtOnce_GetTenNumbers()
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var quotes = new List<QuotesApi.Saved>();
        for (var i = 0; i < 10; i++)
        {
            quotes.Add(await client.SentAsync(token));
        }

        var won = await Task.WhenAll(quotes.Select(quote => client.WinAsync(token, quote.Id, quote.Version).ReadAsync<JobsApi.Won>()));

        won.Select(quote => quote.Job.Number).Order(StringComparer.Ordinal).ShouldBe(Enumerable.Range(1, 10).Select(n => $"İŞ-{n:000}"));
        (await factory.ScalarAsync<long>("SELECT count(DISTINCT quote_id) FROM jobs")).ShouldBe(10);
    }
}
