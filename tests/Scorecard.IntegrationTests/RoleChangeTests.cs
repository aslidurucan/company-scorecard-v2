using System.Net;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>
/// Spec 0003, AC-9 (Req 8): a role changed in the database applies at the next refresh — at most 15 minutes,
/// on the fake clock. The change is one parameterized UPDATE from test code (plan 0003, L-4).
/// </summary>
[Trait("Category", "Integration")]
public class RoleChangeTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private const string Email = "goruntuleyici@kuzey.test";

    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public async ValueTask DisposeAsync() => await SetRoleAsync("goruntuleyici");

    [Fact]
    public async Task NewRole_AppliesAfterRefresh()
    {
        using var client = factory.CreateApiClient();
        var (token, refresh, signedIn) = await client.SignInAsync(Email);
        signedIn.Profile.Permissions.ShouldBe(["scorecard.read"]);
        (await client.GetUsersAsync(token)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        await SetRoleAsync("sahip");

        factory.Clock.Advance(TimeSpan.FromMinutes(15) - TimeSpan.FromTicks(1));
        using (var beforeRefresh = await client.GetUsersAsync(token))
        {
            beforeRefresh.StatusCode.ShouldBe(HttpStatusCode.Forbidden); // the old token still carries the old role
        }

        factory.Clock.Advance(TimeSpan.FromTicks(2)); // 15 minutes + 1 tick: the old token is over
        using (var expired = await client.GetUsersAsync(token))
        {
            expired.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        using var refreshed = await client.RefreshAsync(refresh);
        refreshed.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await refreshed.SignedInAsync();
        body.Profile.Role.ShouldBe("Sahip");
        body.Profile.Permissions.ShouldContain("users.read");
        using var after = await client.GetUsersAsync(body.AccessToken);
        after.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private async Task SetRoleAsync(string role)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = new Npgsql.NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new Npgsql.NpgsqlCommand("UPDATE users SET role = @role WHERE email = @email", connection);
        command.Parameters.AddWithValue("role", role);
        command.Parameters.AddWithValue("email", Email);
        await command.ExecuteNonQueryAsync(ct);
    }
}
