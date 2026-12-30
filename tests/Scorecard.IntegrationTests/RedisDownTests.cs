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
