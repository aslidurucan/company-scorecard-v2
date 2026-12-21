using Npgsql;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>
/// Spec 0002, AC-13. Each test boots its own factory: the seed runs once, at startup, against a fresh database.
/// </summary>
[Trait("Category", "Integration")]
public class SeederTests
{
    [Fact]
    public async Task Development_SeedsTwoOrgsEightUsers()
    {
        await using var factory = await StartAsync(new ApiFactory());

        var rows = await QueryAsync(factory,
            "SELECT o.name, u.role FROM users u JOIN organizations o ON o.id = u.organization_id ORDER BY o.name, u.role");

        rows.Count.ShouldBe(8);
        rows.Select(row => row.Organization).Distinct().Order(StringComparer.Ordinal)
            .ShouldBe(["Boreas Mühendislik", "Kuzey Enerji"]);
        foreach (var organization in rows.GroupBy(row => row.Organization))
        {
            organization.Select(row => row.Role).Order(StringComparer.Ordinal)
                .ShouldBe(["finans", "goruntuleyici", "sahip", "satis"]); // every role exactly once
        }

        factory.Logs.All.ShouldContain("Hazır veri yüklendi: 2 kurum, 8 kullanıcı.");
    }

    [Theory]
    [InlineData("eleven-char")]
    [InlineData("")]
    [InlineData(null)]
    public async Task ShortOrMissingPassword_SeedsNothing(string? password)
    {
        await using var factory = await StartAsync(new ApiFactory { SeedPasswordSetting = password });

        (await QueryAsync(factory, "SELECT name, name FROM organizations")).ShouldBeEmpty();
        factory.Logs.All.ShouldContain("Hazır veri yüklenmedi: Seed__Password tanımlı değil ya da 12 karakterden kısa.");
    }

    [Fact]
    public async Task Production_SeedsNothing()
    {
        await using var factory = await StartAsync(new ApiFactory { EnvironmentName = "Production" });

        (await QueryAsync(factory, "SELECT name, name FROM organizations")).ShouldBeEmpty();
        factory.Logs.All.ShouldNotContain("Hazır veri");
    }

    private static async Task<ApiFactory> StartAsync(ApiFactory factory)
    {
        await factory.InitializeAsync();
        _ = factory.Server; // starts the API: migrations, then the seed
        return factory;
    }

    private static async Task<List<(string Organization, string Role)>> QueryAsync(ApiFactory factory, string sql)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = new List<(string, string)>();
        while (await reader.ReadAsync(ct))
        {
            rows.Add((reader.GetString(0), reader.GetString(1)));
        }

        return rows;
    }
}
