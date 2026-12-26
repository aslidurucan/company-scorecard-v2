using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Scorecard.Infrastructure.Persistence;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>
/// Spec 0004, review round 1 (L-4): the release can be rolled back after quotes were used. Quote events have no IP and
/// event_log accepts no UPDATE, so Down leaves that column as it is. Its own factory: the schema moves under the API.
/// </summary>
[Trait("Category", "Integration")]
public class QuoteMigrationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Down_AfterAQuoteWasOpened_KeepsTheEvents_AndUpWorksAgain()
    {
        using var client = factory.CreateApiClient();
        await client.OpenedAsync(await client.TokenAsync("satis@boreas.test"));
        await using var scope = factory.CreateScopeAs(null);
        var database = scope.ServiceProvider.GetRequiredService<ScorecardDbContext>().Database;

        await database.MigrateAsync("InitialIdentity", TestContext.Current.CancellationToken);

        (await factory.ScalarAsync<bool>("SELECT to_regclass('quotes') IS NULL AND to_regclass('quote_revisions') IS NULL AND to_regclass('customers') IS NULL")).ShouldBeTrue();
        (await factory.ScalarAsync<long>("SELECT count(*) FROM event_log WHERE type = 'QuoteOpened' AND ip IS NULL")).ShouldBe(1);

        await database.MigrateAsync(TestContext.Current.CancellationToken);
        await client.OpenedAsync(await client.TokenAsync("satis@boreas.test"));
    }
}
