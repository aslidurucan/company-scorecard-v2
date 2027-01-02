using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Scorecard.Infrastructure.Persistence;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>
/// Spec 0006 (plan, Risks 4): the release rolls back while no quote is closed, and refuses, losing nothing, once one
/// is. Its own factory: the schema moves under the API.
/// </summary>
[Trait("Category", "Integration")]
public class JobMigrationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Before = "QuotePipeline";

    [Fact]
    public async Task Down_WithOpenQuotesOnly_Works_WithAClosedOne_Refuses()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var quote = await client.OpenedAsync(token);
        await using var scope = factory.CreateScopeAs(null);
        var database = scope.ServiceProvider.GetRequiredService<ScorecardDbContext>().Database;

        await database.MigrateAsync(Before, ct);
        (await factory.ScalarAsync<bool>("SELECT to_regclass('jobs') IS NULL AND to_regclass('revenue_lines') IS NULL")).ShouldBeTrue();
        await database.MigrateAsync(ct);
        (await client.DetailAsync(token, quote.Id)).Status.ShouldBe("TASLAK");

        await factory.ExecuteAsync("UPDATE quotes SET status = 'VAZGECILDI', closed_at = now() WHERE id = @id", ("id", quote.Id));
        (await Should.ThrowAsync<Npgsql.PostgresException>(() => database.MigrateAsync(Before, ct))).MessageText.ShouldContain("closed quotes exist");
        (await factory.ScalarAsync<long>("SELECT count(*) FROM quotes WHERE closed_at IS NOT NULL")).ShouldBe(1);
        (await factory.ScalarAsync<bool>("SELECT to_regclass('jobs') IS NOT NULL")).ShouldBeTrue();

        // The refusal came after newer releases had rolled back; sign-in reads their columns (plan 0009, A-1).
        await database.MigrateAsync(ct);
    }

    /// <summary>BR-2 and BR-4 hold under the application too.</summary>
    [Theory]
    [InlineData("status = 'KAZANILDI'")]
    [InlineData("closed_at = now()")]
    [InlineData("status = 'KAYBEDILDI', closed_at = now()")]
    [InlineData("status = 'VAZGECILDI', closed_at = now(), loss_reason = 'FIYAT'")]
    public async Task Database_RefusesAHalfClosedQuote(string change)
    {
        using var client = factory.CreateApiClient();
        var quote = await client.OpenedAsync(await client.TokenAsync("satis@boreas.test"));

        (await Should.ThrowAsync<Npgsql.PostgresException>(() => factory.ExecuteAsync($"UPDATE quotes SET {change} WHERE id = @id", ("id", quote.Id))))
            .SqlState.ShouldBe("23514");
    }
}
