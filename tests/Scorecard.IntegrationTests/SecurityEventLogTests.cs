using Npgsql;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0002, AC-11: the event log is append-only (BR-21).</summary>
[Trait("Category", "Integration")]
public class SecurityEventLogTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task UpdateDeleteTruncate_AreRejected()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync(ct);
        await Execute(connection, "INSERT INTO event_log (occurred_at, type, ip) VALUES (now(), 'LoginFailed', '198.51.100.250')", ct);

        foreach (var statement in new[]
                 {
                     "UPDATE event_log SET ip = 'changed' WHERE ip = '198.51.100.250'",
                     "DELETE FROM event_log WHERE ip = '198.51.100.250'",
                     "TRUNCATE event_log",
                 })
        {
            var error = await Should.ThrowAsync<PostgresException>(() => Execute(connection, statement, ct));
            error.MessageText.ShouldContain("append-only");
        }

        (await Count(connection, "SELECT count(*) FROM event_log WHERE ip = '198.51.100.250'", ct)).ShouldBe(1);
    }

    internal static async Task Execute(NpgsqlConnection connection, string sql, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(ct);
    }

    internal static async Task<long> Count(NpgsqlConnection connection, string sql, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return (long)(await command.ExecuteScalarAsync(ct))!;
    }
}
