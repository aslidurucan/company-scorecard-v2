using System.Net;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0004, AC-3 (BR-1): numbers per organization and year, under real concurrency.</summary>
[Trait("Category", "Integration")]
public class QuoteNumberTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task BR1_EachOrganizationCountsItsOwn()
    {
        using var client = factory.CreateApiClient();
        var (boreas, kuzey) = (await client.TokenAsync("satis@boreas.test"), await client.TokenAsync("satis@kuzey.test"));

        (await client.OpenedAsync(boreas)).Number.ShouldBe("TKF-2026-001");
        (await client.OpenedAsync(boreas)).Number.ShouldBe("TKF-2026-002");
        (await client.OpenedAsync(kuzey)).Number.ShouldBe("TKF-2026-001");
    }

    [Fact]
    public async Task BR1_IstanbulNewYear_StartsAgain()
    {
        factory.Clock.Reset(new DateTimeOffset(2026, 12, 31, 20, 59, 59, TimeSpan.Zero)); // 23:59:59 in Istanbul
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");

        var last = await client.OpenedAsync(token);
        factory.Clock.Advance(TimeSpan.FromSeconds(1));
        var first = await client.OpenedAsync(token);

        last.Number.ShouldBe("TKF-2026-001");
        first.Number.ShouldBe("TKF-2027-001");
        (await client.ListedAsync(token)).Items.Select(row => row.Number).ShouldBe(["TKF-2027-001", "TKF-2026-001"]);
    }

    [Fact]
    public async Task BR1_After999_FourDigits()
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var quote = await client.OpenedAsync(token);
        await factory.ExecuteAsync("UPDATE quotes SET sequence = 999 WHERE id = @id", ("id", quote.Id));

        (await client.OpenedAsync(token)).Number.ShouldBe("TKF-2026-1000");
        (await client.ListedAsync(token)).Items.Select(row => row.Number).ShouldBe(["TKF-2026-1000", "TKF-2026-999"]);
    }

    [Fact]
    public async Task BR1_TenAtOnce_GetTenNumbers()
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");

        var opened = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => client.OpenedAsync(token)));

        opened.Select(quote => quote.Number).Order(StringComparer.Ordinal)
            .ShouldBe(Enumerable.Range(1, 10).Select(n => $"TKF-2026-{n:000}"));
        (await factory.ScalarAsync<long>("SELECT count(*) FROM customers")).ShouldBe(1);
    }

    /// <summary>The number is always taken: after 20 tries the request ends with 503 and leaves nothing.</summary>
    [Fact]
    public async Task Open_NumberNeverFree_GivesUpAfter20TriesAndSavesNothing()
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        await factory.ExecuteAsync("""
            CREATE SEQUENCE test_tries;
            CREATE FUNCTION test_taken() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                PERFORM nextval('test_tries');
                RAISE unique_violation USING CONSTRAINT = 'ux_quotes_organization_id_year_sequence';
            END $$;
            CREATE TRIGGER test_taken BEFORE INSERT ON quotes FOR EACH ROW EXECUTE FUNCTION test_taken();
            """);
        try
        {
            using var response = await client.OpenAsync(token, new QuotesApi.Form());

            response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
            (await response.ProblemAsync()).Type.ShouldBe("urn:scorecard:unavailable");
            (await factory.ScalarAsync<long>("SELECT last_value FROM test_tries")).ShouldBe(20);
            (await factory.ScalarAsync<long>("SELECT (SELECT count(*) FROM quotes) + (SELECT count(*) FROM customers)")).ShouldBe(0);
        }
        finally
        {
            await factory.ExecuteAsync("DROP TRIGGER test_taken ON quotes; DROP FUNCTION test_taken(); DROP SEQUENCE test_tries;");
        }
    }
}
