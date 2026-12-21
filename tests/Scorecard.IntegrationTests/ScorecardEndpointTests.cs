using System.Net;
using System.Net.Http.Json;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0001 (Karne) and spec 0002, AC-6 and AC-10: a session is required; the organization comes from it.</summary>
[Trait("Category", "Integration")]
public class ScorecardEndpointTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private sealed record ScorecardResponse(string Period, bool HasData, string OrganizationName);

    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task GetScorecard_ReturnsCurrentQuarterAndNoData()
    {
        using var client = factory.CreateApiClient();
        var (accessToken, _, _) = await client.SignInAsync("goruntuleyici@boreas.test");

        using var response = await client.GetScorecardAsync(accessToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.GetValues("X-Content-Type-Options").ShouldContain("nosniff");
        var body = await response.Content.ReadFromJsonAsync<ScorecardResponse>(TestContext.Current.CancellationToken);
        body.ShouldNotBeNull();
        body.Period.ShouldBe("2026 Q4");
        body.HasData.ShouldBeFalse();
    }

    [Fact]
    public async Task GetScorecard_NoSession_Returns401()
    {
        using var client = factory.CreateApiClient();

        using var response = await client.GetScorecardAsync(accessToken: null);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldNotContain("2026 Q4");
    }

    [Fact]
    public async Task GetScorecard_ReturnsOwnOrganization()
    {
        using var client = factory.CreateApiClient();
        var (boreas, _, _) = await client.SignInAsync("finans@boreas.test");
        var (kuzey, _, _) = await client.SignInAsync("finans@kuzey.test");

        using var boreasResponse = await client.GetScorecardAsync(boreas);
        using var kuzeyResponse = await client.GetScorecardAsync(kuzey);

        (await boreasResponse.Content.ReadFromJsonAsync<ScorecardResponse>(TestContext.Current.CancellationToken))!
            .OrganizationName.ShouldBe("Boreas Mühendislik");
        (await kuzeyResponse.Content.ReadFromJsonAsync<ScorecardResponse>(TestContext.Current.CancellationToken))!
            .OrganizationName.ShouldBe("Kuzey Enerji");
    }

    [Fact]
    public async Task KuzeyResponses_NeverContainBoreas()
    {
        using var client = factory.CreateApiClient();
        var ct = TestContext.Current.CancellationToken;

        using var login = await client.LoginAsync("satis@kuzey.test", ApiFactory.SeedPassword);
        var signedIn = await login.SignedInAsync();
        using var refresh = await client.RefreshAsync(login.RefreshToken());
        var refreshed = await refresh.SignedInAsync();
        using var scorecard = await client.GetScorecardAsync(refreshed.AccessToken);

        signedIn.Profile.OrganizationName.ShouldBe("Kuzey Enerji");
        refreshed.Profile.Role.ShouldBe("Satış");
        foreach (var response in new[] { login, refresh, scorecard })
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await response.Content.ReadAsStringAsync(ct)).ShouldNotContain("Boreas");
        }
    }
}
