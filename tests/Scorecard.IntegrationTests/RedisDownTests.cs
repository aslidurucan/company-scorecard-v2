using System.Net;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>
/// Spec 0002 (plan, Risks): Redis unreachable → fail closed. Sign-in answers 503 (no unchecked sign-in) and a
/// session request answers 503 (no unchecked session). A fresh factory per test: Redis is stopped.
/// </summary>
[Trait("Category", "Integration")]
public class RedisDownTests
{
    [Fact]
    public async Task RedisDown_SignInAndSessionRequests_Answer503()
    {
        await using var factory = new ApiFactory { ProductRedisLimits = true };
        await factory.InitializeAsync();
        using var client = factory.CreateApiClient();
        var (accessToken, refreshToken, _) = await client.SignInAsync("sahip@boreas.test");

        await factory.Redis.StopAsync(TestContext.Current.CancellationToken);

        using var login = await client.LoginAsync("sahip@boreas.test", ApiFactory.SeedPassword);
        using var scorecard = await client.GetScorecardAsync(accessToken);
        using var logout = await client.LogoutAsync(refreshToken);

        login.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await login.ProblemAsync()).Type.ShouldBe("urn:scorecard:unavailable");
        scorecard.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        logout.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        logout.RefreshSetCookie().ShouldBeNull(); // the cookie stays: the client must not think it signed out
    }

    /// <summary>Spec 0008: without its counter the open surface stays shut; nothing is used up.</summary>
    [Fact]
    public async Task RedisDown_InvitationPreviewAndAccept_Answer503AndKeepTheInvitation()
    {
        await using var factory = new ApiFactory { ProductRedisLimits = true };
        await factory.InitializeAsync();
        using var client = factory.CreateApiClient();
        var ready = await client.InvitedAsync(await client.TokenAsync("sahip@boreas.test"), "redissiz@boreas.test");

        await factory.Redis.StopAsync(TestContext.Current.CancellationToken);

        using var preview = await client.PreviewAsync(ready.Token);
        using var accept = await client.AcceptAsync(ready.Token);

        foreach (var response in new[] { preview, accept })
        {
            response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
            (await response.ProblemAsync()).Type.ShouldBe("urn:scorecard:unavailable");
        }

        (await factory.ScalarAsync<long>("SELECT count(*) FROM invitations")).ShouldBe(1);
        (await factory.ScalarAsync<long>("SELECT count(*) FROM users WHERE email = 'redissiz@boreas.test'")).ShouldBe(0);
    }

    [Fact]
    public async Task PostgresDownAtLogout_Answers503AndKeepsTheCookie()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        using var client = factory.CreateApiClient();
        var (_, refreshToken, _) = await client.SignInAsync("sahip@boreas.test");

        await factory.Postgres.StopAsync(TestContext.Current.CancellationToken);
        using var logout = await client.LogoutAsync(refreshToken);

        logout.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        logout.RefreshSetCookie().ShouldBeNull();
    }
}
