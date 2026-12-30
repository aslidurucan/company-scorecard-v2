using System.Net;
using Shouldly;

namespace Scorecard.IntegrationTests;

[Trait("Category", "Integration")]
public class HealthTests
{
    private static async Task<(HttpStatusCode Status, string Body)> GetHealthAsync(HttpClient client)
    {
        using var response = await client.GetAsync(new Uri("/health", UriKind.Relative), TestContext.Current.CancellationToken);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Health_AllUp_ReturnsHealthy()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        using var client = factory.CreateClient();

        var (status, body) = await GetHealthAsync(client);

        status.ShouldBe(HttpStatusCode.OK);
        body.ShouldBe("Healthy");
    }

    [Fact]
    public async Task Health_PostgresDown_ReturnsUnhealthy()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        using var client = factory.CreateClient(); // the server starts with both dependencies up
        (await GetHealthAsync(client)).Status.ShouldBe(HttpStatusCode.OK);
        await factory.Postgres.StopAsync(TestContext.Current.CancellationToken);

        var (status, body) = await GetHealthAsync(client);

        status.ShouldBe(HttpStatusCode.ServiceUnavailable);
        body.ShouldBe("Unhealthy");
    }

    [Fact]
    public async Task Health_RedisDown_ReturnsUnhealthy()
    {
        await using var factory = new ApiFactory { ProductRedisLimits = true };
        await factory.InitializeAsync();
        using var client = factory.CreateClient();
        (await GetHealthAsync(client)).Status.ShouldBe(HttpStatusCode.OK);
        await factory.Redis.StopAsync(TestContext.Current.CancellationToken);

        var (status, body) = await GetHealthAsync(client);

        status.ShouldBe(HttpStatusCode.ServiceUnavailable);
        body.ShouldBe("Unhealthy");
    }
}
