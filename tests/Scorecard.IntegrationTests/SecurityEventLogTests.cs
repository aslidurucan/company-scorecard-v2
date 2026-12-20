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

    /// <summary>Each event of Req 10 with time, organization and user (when known) and IP.</summary>
    [Fact]
    public async Task EachEvent_IsRecordedWithContext()
    {
        var ct = TestContext.Current.CancellationToken;

        using (var success = factory.CreateApiClient("198.51.100.81"))
        {
            var (_, refresh, _) = await success.SignInAsync("sahip@kuzey.test");
            (await success.LogoutAsync(refresh)).Dispose();
        }

        using (var failure = factory.CreateApiClient("198.51.100.82"))
        {
            (await failure.LoginAsync("sahip@kuzey.test", "wrong-password-1234")).Dispose();
            (await failure.LoginAsync("nobody@kuzey.test", "wrong-password-1234")).Dispose();
        }

        using (var locker = factory.CreateApiClient("198.51.100.83"))
        {
            for (var i = 0; i < 5; i++)
            {
                (await locker.LoginAsync("satis@kuzey.test", "wrong-password-1234")).Dispose();
            }
        }

        using (var flooder = factory.CreateApiClient("198.51.100.84"))
        {
            for (var i = 1; i <= 12; i++)
            {
                (await flooder.LoginAsync($"nobody-{i}@kuzey.test", "wrong-password-1234")).Dispose();
            }
        }

        using (var thief = factory.CreateApiClient("198.51.100.85"))
        {
            var (_, first, _) = await thief.SignInAsync("finans@kuzey.test");
            (await thief.RefreshAsync(first)).Dispose();
            (await thief.RefreshAsync(first)).Dispose();
        }

        await using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync(ct);
        var rows = await RowsAsync(connection, ct);

        rows.ShouldAllBe(row => row.OccurredAt == ApiFactory.Now);
        Single(rows, "198.51.100.81", "LoginSucceeded").UserId.ShouldNotBeNull();
        var logout = Single(rows, "198.51.100.81", "Logout");
        logout.UserId.ShouldNotBeNull();
        logout.OrganizationId.ShouldNotBeNull();

        var failed = rows.Where(row => row.Ip == "198.51.100.82" && row.Type == "LoginFailed").ToList();
        failed.Count.ShouldBe(2);
        failed.Count(row => row.UserId is not null && row.OrganizationId is not null).ShouldBe(1); // the known e-mail
        failed.Count(row => row.UserId is null && row.OrganizationId is null).ShouldBe(1); // the unknown one

        Single(rows, "198.51.100.83", "AccountLocked").UserId.ShouldNotBeNull();
        var limited = Single(rows, "198.51.100.84", "IpRateLimited"); // once per window, not per refused attempt
        limited.UserId.ShouldBeNull();
        Single(rows, "198.51.100.85", "RefreshTokenReused").UserId.ShouldNotBeNull();
    }

    private static (DateTimeOffset OccurredAt, string Type, Guid? OrganizationId, Guid? UserId, string Ip) Single(
        IEnumerable<(DateTimeOffset OccurredAt, string Type, Guid? OrganizationId, Guid? UserId, string Ip)> rows, string ip, string type) =>
        rows.Where(row => row.Ip == ip && row.Type == type).ShouldHaveSingleItem();

    private static async Task<List<(DateTimeOffset OccurredAt, string Type, Guid? OrganizationId, Guid? UserId, string Ip)>> RowsAsync(
        NpgsqlConnection connection, CancellationToken ct)
    {
        var rows = new List<(DateTimeOffset, string, Guid?, Guid?, string)>();
        await using var command = new NpgsqlCommand(
            "SELECT occurred_at, type, organization_id, user_id, ip FROM event_log WHERE ip LIKE '198.51.100.8_'", connection);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            rows.Add((
                reader.GetFieldValue<DateTimeOffset>(0),
                reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetGuid(2),
                reader.IsDBNull(3) ? null : reader.GetGuid(3),
                reader.GetString(4)));
        }

        return rows;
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
