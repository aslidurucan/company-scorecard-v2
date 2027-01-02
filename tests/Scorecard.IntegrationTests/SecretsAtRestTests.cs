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
    private static readonly string[] Tables = ["organizations", "users", "sessions", "refresh_tokens", "event_log", "invitations", "password_resets"];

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

    /// <summary>Spec 0008, AC-9: neither the link nor the chosen password, pending or accepted; the hash is there.</summary>
    [Fact]
    public async Task InvitationLinkAndPassword_NotInDatabaseOrLogs()
    {
        const string password = "Secilen-Gizli-Parola-1";
        using var client = factory.CreateApiClient("203.0.113.72");
        var owner = await client.TokenAsync("sahip@boreas.test");
        var pending = await client.InvitedAsync(owner, "gizli.bekleyen@ornek.test");
        var renewed = await client.RenewAsync(owner, pending.Id).ReadAsync<InvitationsApi.Ready>();
        var accepted = await client.InvitedAsync(owner, "gizli.kabul@ornek.test");
        (await client.PreviewAsync(accepted.Token)).Dispose();
        (await client.AcceptAsync(accepted.Token, "kisa-gizli")).Dispose();
        (await client.AcceptAsync(accepted.Token, password)).Dispose();

        var database = await DumpAsync(Tables);
        var logs = factory.Logs.All;

        foreach (var secret in new[] { pending.Token, renewed.Token, accepted.Token, password, "kisa-gizli" })
        {
            database.ShouldNotContain(secret);
            logs.ShouldNotContain(secret);
        }

        logs.ShouldNotContain("gizli.bekleyen@ornek.test");
        logs.ShouldNotContain("gizli.kabul@ornek.test");
        database.ShouldContain("token_hash");
        database.ShouldContain("gizli.kabul@ornek.test"); // accepted: the user is there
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
