using System.Net;
using System.Net.Http.Json;
using Shouldly;

namespace Scorecard.IntegrationTests;

[Trait("Category", "Integration")]
public class ScorecardEndpointTests
{
    private sealed record ScorecardResponse(string Period, bool HasData);

    [Fact]
    public async Task GetScorecard_ReturnsCurrentQuarterAndNoData()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/api/scorecard", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.GetValues("X-Content-Type-Options").ShouldContain("nosniff");
        var body = await response.Content.ReadFromJsonAsync<ScorecardResponse>(TestContext.Current.CancellationToken);
        body.ShouldNotBeNull();
        body.Period.ShouldBe("2026 Q4");
        body.HasData.ShouldBeFalse();
    }
}
