using System.Net;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0002, AC-8: "Çıkış" closes only that session, at once.</summary>
[Trait("Category", "Integration")]
public class LogoutTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Logout_RevokesSessionImmediately()
    {
        using var client = factory.CreateApiClient();
        var (accessToken, refreshToken, _) = await client.SignInAsync("sahip@boreas.test");

        using var logout = await client.LogoutAsync(refreshToken);

        logout.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await client.GetScorecardAsync(accessToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.RefreshAsync(refreshToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Logout_OtherBrowserSessionContinues()
    {
        using var laptop = factory.CreateApiClient("203.0.113.51");
        using var phone = factory.CreateApiClient("203.0.113.52");
        var (_, laptopRefresh, _) = await laptop.SignInAsync("sahip@boreas.test");
        var (phoneAccess, phoneRefresh, _) = await phone.SignInAsync("sahip@boreas.test");

        (await laptop.LogoutAsync(laptopRefresh)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await phone.GetScorecardAsync(phoneAccess)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await phone.RefreshAsync(phoneRefresh)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Logout_ClearsCookie()
    {
        using var client = factory.CreateApiClient();
        var (_, refreshToken, _) = await client.SignInAsync("sahip@boreas.test");

        using var logout = await client.LogoutAsync(refreshToken);

        var cookie = logout.RefreshSetCookie();
        cookie.ShouldNotBeNull();
        logout.RefreshToken().ShouldBeNull();
        cookie.ShouldContain("expires=Thu, 01 Jan 1970", Case.Insensitive);
        cookie.ShouldContain("path=/", Case.Insensitive);
        cookie.ShouldContain("secure", Case.Insensitive);
        cookie.ShouldContain("samesite=strict", Case.Insensitive);
        cookie.ShouldContain("httponly", Case.Insensitive);
    }

    [Fact]
    public async Task Logout_WithExpiredAccessToken_Works()
    {
        using var client = factory.CreateApiClient();
        var (_, refreshToken, _) = await client.SignInAsync("sahip@boreas.test");
        factory.Clock.Advance(TimeSpan.FromMinutes(20));

        (await client.LogoutAsync(refreshToken)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await client.RefreshAsync(refreshToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Logout_WithoutCsrfHeader_Returns401AndKeepsTheSession()
    {
        using var client = factory.CreateApiClient();
        var (accessToken, refreshToken, _) = await client.SignInAsync("sahip@boreas.test");

        (await client.LogoutAsync(refreshToken, csrfHeader: false)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.GetScorecardAsync(accessToken)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
