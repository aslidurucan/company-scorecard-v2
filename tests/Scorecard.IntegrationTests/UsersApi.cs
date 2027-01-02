using System.Net;
using Scorecard.Domain.Identity;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Managing users as the client does (spec 0009).</summary>
public static class UsersApi
{
    public const string SessionEndedType = "urn:scorecard:auth:unauthorized";

    public sealed record Detail(
        Guid Id, string Name, string Email, string Role, string OrganizationName, string Status, int Version, string RoleCode, bool IsSelf,
        PasswordResetsApi.Pending? PasswordReset = null);

    /// <summary>One Boreas user of a test's own, signing in with the seed password.</summary>
    public static async Task<Detail> NewUserAsync(this ApiFactory factory, Role role = Role.Satis, string name = "Derya Akın")
    {
        var email = $"{Guid.NewGuid():N}@boreas.test";
        var id = await factory.AddUserAsync(email, name, role);
        return new Detail(id, name, email, role.DisplayName(), "Boreas Mühendislik", "active", 0, role.Code(), IsSelf: false);
    }

    public static Task<Detail> UserAsync(this HttpClient client, string token, Guid id) => client.GetUserAsync(token, id.ToString()).ReadAsync<Detail>();

    public static Task<HttpResponseMessage> ChangeRoleAsync(this HttpClient client, string token, object id, string? role, int? version) =>
        client.SendJsonAsync(HttpMethod.Post, $"/api/users/{id}/role", new { role, version }, token);

    public static Task<HttpResponseMessage> DisableAsync(this HttpClient client, string token, object id, int? version) =>
        client.SendJsonAsync(HttpMethod.Post, $"/api/users/{id}/disable", new { version }, token);

    public static Task<HttpResponseMessage> EnableAsync(this HttpClient client, string token, object id, int? version) =>
        client.SendJsonAsync(HttpMethod.Post, $"/api/users/{id}/enable", new { version }, token);

    public static async Task ShouldBeRefusedAsync(this Task<HttpResponseMessage> sending, HttpStatusCode status, string type)
    {
        using var response = await sending;
        response.StatusCode.ShouldBe(status);
        (await response.ProblemAsync()).Type.ShouldBe(type);
    }

    /// <summary>Users, their sessions' ends, invitations and password links: what a refused or failed change must leave as it was.</summary>
    public static Task<string> AccessSnapshotAsync(this ApiFactory factory) => factory.ScalarAsync<string>(
        """
        SELECT concat_ws('|',
            (SELECT string_agg(u::text, ';' ORDER BY id) FROM users u),
            (SELECT string_agg(concat(s.id, s.revoked_at), ';' ORDER BY id) FROM sessions s),
            (SELECT string_agg(i::text, ';' ORDER BY id) FROM invitations i),
            (SELECT string_agg(r::text, ';' ORDER BY id) FROM password_resets r),
            (SELECT count(*) FROM event_log WHERE type LIKE 'User%' OR type LIKE 'Invitation%' OR type LIKE 'PasswordReset%'))
        """);

    /// <summary>
    /// Requests in a known order on one locked row: the test holds the row, starts each request once the one before it
    /// waits, then runs <paramref name="beforeRelease"/> and lets them go. PostgreSQL serves the waiters in turn.
    /// </summary>
    public static async Task<HttpResponseMessage[]> InTurnAsync(
        this ApiFactory factory, string table, string where, Guid id, Func<Task>? beforeRelease, params Func<Task<HttpResponseMessage>>[] requests)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = new Npgsql.NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync(ct);
        await using var hold = await connection.BeginTransactionAsync(ct);
        await using (var command = new Npgsql.NpgsqlCommand($"SELECT 1 FROM {table} WHERE {where} = @id FOR NO KEY UPDATE", connection, hold))
        {
            command.Parameters.AddWithValue("id", id);
            (await command.ExecuteScalarAsync(ct)).ShouldNotBeNull();
        }

        var running = new List<Task<HttpResponseMessage>>();
        foreach (var request in requests)
        {
            running.Add(request());
            for (var tries = 0; await factory.ScalarAsync<long>("SELECT count(*) FROM pg_stat_activity WHERE wait_event_type = 'Lock'") < running.Count; tries++)
            {
                tries.ShouldBeLessThan(400, $"request {running.Count} should be waiting for the row");
                await Task.Delay(25, ct);
            }
        }

        if (beforeRelease is not null)
        {
            await beforeRelease();
        }

        await hold.RollbackAsync(ct);
        return await Task.WhenAll(running);
    }

    public static Task<HttpResponseMessage[]> UserInTurnAsync(this ApiFactory factory, Guid userId, params Func<Task<HttpResponseMessage>>[] requests) =>
        factory.InTurnAsync("users", "id", userId, null, requests);
}
