using System.Net;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0002, AC-4: more than 10 attempts a minute from one IP are refused with 429.</summary>
[Trait("Category", "Integration")]
public class IpLimitTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private static readonly TimeSpan Instant = TimeSpan.FromMilliseconds(1);

    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Login_EleventhAttemptPerMinute_Returns429()
    {
        using var client = factory.CreateApiClient("198.51.100.41");
        await AttemptAsync(client, 10);

        using var eleventh = await client.LoginAsync("sahip@boreas.test", ApiFactory.SeedPassword);

        eleventh.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        eleventh.Headers.RetryAfter?.Delta.ShouldBe(TimeSpan.FromSeconds(60));
        var problem = await eleventh.ProblemAsync();
        problem.Type.ShouldBe("urn:scorecard:auth:rate-limited");
        problem.Title.ShouldBe("Çok fazla deneme. Lütfen bir dakika sonra tekrar deneyin.");
    }

    [Fact]
    public async Task AfterMinute_AcceptedAgain()
    {
        using var client = factory.CreateApiClient("198.51.100.42");
        await AttemptAsync(client, 10);
        (await client.LoginAsync("nobody-11@boreas.test", "wrong-password-1234")).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);

        factory.Clock.Advance(TimeSpan.FromMinutes(1) - Instant);
        using var justBefore = await client.LoginAsync("sahip@boreas.test", ApiFactory.SeedPassword);
        factory.Clock.Advance(Instant * 2);
        using var justAfter = await client.LoginAsync("sahip@boreas.test", ApiFactory.SeedPassword);

        justBefore.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        justAfter.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task OtherIp_IsNotLimited()
    {
        using var limited = factory.CreateApiClient("198.51.100.43");
        using var other = factory.CreateApiClient("198.51.100.44");
        await AttemptAsync(limited, 11, expectLast: HttpStatusCode.TooManyRequests);

        using var response = await other.LoginAsync("sahip@boreas.test", ApiFactory.SeedPassword);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    /// <summary>Different unknown e-mails, so no e-mail lock interferes.</summary>
    private static async Task AttemptAsync(HttpClient client, int times, HttpStatusCode? expectLast = null)
    {
        for (var i = 1; i <= times; i++)
        {
            using var response = await client.LoginAsync($"nobody-{i}@boreas.test", "wrong-password-1234");
            response.StatusCode.ShouldBe(i == times && expectLast is { } last ? last : HttpStatusCode.Unauthorized);
        }
    }
}
