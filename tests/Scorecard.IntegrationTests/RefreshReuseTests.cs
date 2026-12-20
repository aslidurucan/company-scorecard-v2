using System.Net;
using Npgsql;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0002, AC-9: a refresh token used twice revokes the whole session; no grace window.</summary>
[Trait("Category", "Integration")]
public class RefreshReuseTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task ReusedRefreshToken_RevokesWholeSession()
    {
        const string ip = "203.0.113.61";
        using var client = factory.CreateApiClient(ip);
        var (_, first, _) = await client.SignInAsync("finans@boreas.test");
        using var rotated = await client.RefreshAsync(first);
        var second = rotated.RefreshToken()!;
        var secondAccess = (await rotated.SignedInAsync()).AccessToken;

        using var reuse = await client.RefreshAsync(first);

        reuse.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.RefreshAsync(second)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.GetScorecardAsync(secondAccess)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await ReuseEventsAsync(ip)).ShouldBe(1);
    }

    [Fact]
    public async Task ConcurrentRefresh_SecondIsReuse_RevokesSession()
    {
        const string ip = "203.0.113.62";
        using var tabOne = factory.CreateApiClient(ip);
        using var tabTwo = factory.CreateApiClient(ip);
        var (_, shared, _) = await tabOne.SignInAsync("finans@kuzey.test");

        var responses = await Task.WhenAll(tabOne.RefreshAsync(shared), tabTwo.RefreshAsync(shared));

        responses.Select(r => r.StatusCode).Order().ShouldBe([HttpStatusCode.OK, HttpStatusCode.Unauthorized]);
        var winner = responses.Single(r => r.StatusCode == HttpStatusCode.OK);
        var winnerAccess = (await winner.SignedInAsync()).AccessToken;
        (await tabOne.RefreshAsync(winner.RefreshToken())).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await tabOne.GetScorecardAsync(winnerAccess)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await ReuseEventsAsync(ip)).ShouldBe(1);
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }

    private async Task<long> ReuseEventsAsync(string ip)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand("SELECT count(*) FROM event_log WHERE type = 'RefreshTokenReused' AND ip = @ip", connection);
        command.Parameters.AddWithValue("ip", ip);
        return (long)(await command.ExecuteScalarAsync(ct))!;
    }
}
