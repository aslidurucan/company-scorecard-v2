using System.Text;
using Npgsql;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>
/// Spec 0002, AC-12: no password or refresh token in clear in the database or the app's logs; and (KVKK,
/// docs/security.md) no e-mail in event_log or the logs. The users table holds the normalized e-mail by design.
/// </summary>
[Trait("Category", "Integration")]
public class SecretsAtRestTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private static readonly string[] Tables = ["organizations", "users", "sessions", "refresh_tokens", "event_log"];

    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task PasswordAndRefreshToken_NotInDatabaseOrLogs()
    {
        const string wrongPassword = "Wrong-But-Secret-Password-987";
        using var client = factory.CreateApiClient();
        (await client.LoginAsync("sahip@boreas.test", wrongPassword)).Dispose();
        var (_, firstRefresh, _) = await client.SignInAsync("sahip@boreas.test");
        using var refresh = await client.RefreshAsync(firstRefresh);
        var secondRefresh = refresh.RefreshToken()!;

        var database = await DumpAsync(Tables);
        var logs = factory.Logs.All;

        foreach (var secret in new[] { ApiFactory.SeedPassword, wrongPassword, firstRefresh, secondRefresh })
        {
            database.ShouldNotContain(secret);
            logs.ShouldNotContain(secret);
        }

        database.ShouldContain("AQAAAA"); // the PBKDF2 hash format marker: the password is stored, hashed
    }

    [Fact]
    public async Task Email_NotInEventLogOrLogs()
    {
        using var client = factory.CreateApiClient("203.0.113.71");
        await client.SignInAsync("satis@boreas.test");
        (await client.LoginAsync("ghost.user@boreas.test", "whatever-password")).Dispose();

        var eventLog = await DumpAsync(["event_log"]);
        var logs = factory.Logs.All;

        foreach (var email in new[] { "satis@boreas.test", "ghost.user@boreas.test", "ghost.user" })
        {
            eventLog.ShouldNotContain(email);
            logs.ShouldNotContain(email);
        }

        eventLog.ShouldContain("203.0.113.71"); // the events are there, with the IP
    }

    private async Task<string> DumpAsync(IEnumerable<string> tables)
    {
        var ct = TestContext.Current.CancellationToken;
        var dump = new StringBuilder();
        await using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync(ct);
        foreach (var table in tables)
        {
            await using var command = new NpgsqlCommand($"SELECT row_to_json(t)::text FROM {table} t", connection);
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                dump.AppendLine(reader.GetString(0));
            }
        }

        return dump.ToString();
    }
}
