using System.Net;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0002, AC-7: 15 minutes access, 7 days idle, 30 days absolute — one instant (1 ms) before and after.</summary>
[Trait("Category", "Integration")]
public class SessionLifetimeTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private static readonly TimeSpan Instant = TimeSpan.FromMilliseconds(1);

    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task AccessToken_At15MinBoundary()
    {
        using var client = factory.CreateApiClient();
        var (accessToken, _, _) = await client.SignInAsync("sahip@boreas.test");

        factory.Clock.Advance(TimeSpan.FromMinutes(15) - Instant);
        using var justBefore = await client.GetScorecardAsync(accessToken);
        factory.Clock.Advance(Instant * 2);
        using var justAfter = await client.GetScorecardAsync(accessToken);

        justBefore.StatusCode.ShouldBe(HttpStatusCode.OK);
        justAfter.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Refresh_AfterAccessExpiry_GivesAWorkingTokenAndRotatesTheCookie()
    {
        using var client = factory.CreateApiClient();
        var (_, refreshToken, _) = await client.SignInAsync("sahip@boreas.test");
        factory.Clock.Advance(TimeSpan.FromMinutes(16));

        using var refresh = await client.RefreshAsync(refreshToken);
        var body = await refresh.SignedInAsync();
        using var scorecard = await client.GetScorecardAsync(body.AccessToken);

        refresh.StatusCode.ShouldBe(HttpStatusCode.OK);
        // Field by field: the profile now carries a list (plan 0003, L-1); the permissions are the role's (spec 0003).
        body.Profile.Name.ShouldBe("Selim Boreas");
        body.Profile.Role.ShouldBe("Sahip");
        body.Profile.OrganizationName.ShouldBe("Boreas Mühendislik");
        body.Profile.Permissions.ShouldBe(["expenses.read", "jobs.read", "quotes.read", "quotes.write", "scorecard.read", "targets.write", "users.read", "users.write"]);
        refresh.RefreshToken().ShouldNotBe(refreshToken);
        scorecard.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Refresh_WithoutCsrfHeader_Returns401()
    {
        using var client = factory.CreateApiClient();
        var (_, refreshToken, _) = await client.SignInAsync("sahip@boreas.test");

        using var response = await client.RefreshAsync(refreshToken, csrfHeader: false);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.RefreshAsync(refreshToken)).StatusCode.ShouldBe(HttpStatusCode.OK); // the token was not used
    }

    [Fact]
    public async Task Refresh_Idle7Days_And_Absolute30Days()
    {
        using var client = factory.CreateApiClient();

        // 7 days idle: one instant before still refreshes.
        var (_, idleBefore, _) = await client.SignInAsync("sahip@boreas.test");
        factory.Clock.Advance(TimeSpan.FromDays(7) - Instant);
        (await client.RefreshAsync(idleBefore)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // 7 days idle: one instant after has ended.
        var (_, idleAfter, _) = await client.SignInAsync("sahip@boreas.test");
        factory.Clock.Advance(TimeSpan.FromDays(7) + Instant);
        using (var ended = await client.RefreshAsync(idleAfter))
        {
            ended.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            ended.RefreshSetCookie().ShouldNotBeNull().ShouldContain("expires=Thu, 01 Jan 1970", Case.Insensitive);
        }

        // 30 days absolute: used every 6 days, it still ends 30 days after opening.
        var (_, token, _) = await client.SignInAsync("sahip@boreas.test");
        for (var day = 6; day < 30; day += 6)
        {
            factory.Clock.Advance(TimeSpan.FromDays(6));
            using var refresh = await client.RefreshAsync(token);
            refresh.StatusCode.ShouldBe(HttpStatusCode.OK);
            token = refresh.RefreshToken()!;
        }

        factory.Clock.Advance(TimeSpan.FromDays(6) - Instant); // 30 days minus an instant after opening
        using (var justBefore = await client.RefreshAsync(token))
        {
            justBefore.StatusCode.ShouldBe(HttpStatusCode.OK);
            token = justBefore.RefreshToken()!;
        }

        factory.Clock.Advance(Instant * 2);
        (await client.RefreshAsync(token)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
}
