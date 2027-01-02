using System.Net;
using System.Net.Http.Json;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Invitations as the client calls them (spec 0008).</summary>
public static class InvitationsApi
{
    public const string Password = "davet-parolasi-1";

    public sealed record Ready(Guid Id, string Token, DateTimeOffset ExpiresAt);

    public sealed record Detail(Guid Id, string Name, string Email, string Role, string OrganizationName, string Status, DateTimeOffset ExpiresAt);

    public sealed record Preview(string OrganizationName, string Name, string Email, string Role);

    public sealed record ListRow(Guid Id, string Name, string Email, string Role, string Status);

    /// <summary>Everything a client can see of an answer.</summary>
    public sealed record Snapshot(HttpStatusCode Status, string Body, string Headers);

    public static Task<HttpResponseMessage> InviteAsync(
        this HttpClient client, string token, string? email, string? role = "satis", string? name = "Yeni Kişi") =>
        client.SendJsonAsync(HttpMethod.Post, "/api/invitations", new { name, email, role }, token);

    public static Task<Ready> InvitedAsync(this HttpClient client, string token, string email, string role = "satis", string name = "Yeni Kişi") =>
        client.InviteAsync(token, email, role, name).ReadAsync<Ready>(HttpStatusCode.Created);

    public static Task<HttpResponseMessage> RenewAsync(this HttpClient client, string token, object id) =>
        client.SendJsonAsync(HttpMethod.Post, $"/api/invitations/{id}/renew", null, token);

    public static Task<HttpResponseMessage> CancelAsync(this HttpClient client, string token, object id) =>
        client.SendJsonAsync(HttpMethod.Post, $"/api/invitations/{id}/cancel", null, token);

    public static Task<Detail> InvitationAsync(this HttpClient client, string token, Guid id) =>
        client.GetAsync($"/api/invitations/{id}", token).ReadAsync<Detail>();

    public static Task<HttpResponseMessage> PreviewAsync(this HttpClient client, string? link) =>
        client.PostAsJsonAsync("/api/invitations/preview", new { token = link }, TestContext.Current.CancellationToken);

    public static Task<HttpResponseMessage> AcceptAsync(this HttpClient client, string? link, string? password = Password) =>
        client.PostAsJsonAsync("/api/invitations/accept", new { token = link, password }, TestContext.Current.CancellationToken);

    public static Task<List<ListRow>> UserRowsAsync(this HttpClient client, string token) =>
        client.GetUsersAsync(token).ReadAsync<List<ListRow>>();

    public static async Task<HttpStatusCode> StatusAsync(this Task<HttpResponseMessage> sending)
    {
        using var response = await sending;
        return response.StatusCode;
    }

    public static async Task<Snapshot> SnapshotAsync(this Task<HttpResponseMessage> sending)
    {
        using var response = await sending;
        var headers = string.Join('\n', response.Headers.Concat(response.Content.Headers)
            .OrderBy(header => header.Key, StringComparer.Ordinal)
            .Select(header => $"{header.Key}: {string.Join(",", header.Value)}"));
        return new Snapshot(response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), headers);
    }

    /// <summary>
    /// A real, repeatable race: writes to invitations are held until every request has read the same state and waits to
    /// write; then all go at once.
    /// </summary>
    public static async Task<HttpResponseMessage[]> InvitationRaceAsync(this ApiFactory factory, params Func<Task<HttpResponseMessage>>[] requests)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = new Npgsql.NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync(ct);
        await using var hold = await connection.BeginTransactionAsync(ct);
        await using (var command = new Npgsql.NpgsqlCommand("LOCK TABLE invitations IN SHARE MODE", connection, hold))
        {
            await command.ExecuteNonQueryAsync(ct);
        }

        var running = requests.Select(request => request()).ToArray();
        for (var tries = 0; await factory.ScalarAsync<long>("SELECT count(*) FROM pg_stat_activity WHERE wait_event_type = 'Lock'") < requests.Length; tries++)
        {
            tries.ShouldBeLessThan(400, "every request should be waiting to write");
            await Task.Delay(25, ct);
        }

        await hold.RollbackAsync(ct);
        return await Task.WhenAll(running);
    }
}
