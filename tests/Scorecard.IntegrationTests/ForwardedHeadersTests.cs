using System.Net;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>
/// Spec 0002, AC-4 (plan M-5): X-Forwarded-For is honored only from the trusted proxy network
/// (<see cref="ApiFactory.TrustedProxyNetwork"/>), and then only its last hop.
/// </summary>
[Trait("Category", "Integration")]
public class ForwardedHeadersTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task TrustedProxy_UsesForwardedFor()
    {
        using var proxy = factory.CreateApiClient("10.213.0.5");
        for (var i = 1; i <= 10; i++)
        {
            (await proxy.LoginAsync($"nobody-{i}@boreas.test", "wrong-password-1234", forwardedFor: "198.51.100.1")).StatusCode
                .ShouldBe(HttpStatusCode.Unauthorized);
        }

        using var sameClient = await proxy.LoginAsync("nobody-11@boreas.test", "wrong-password-1234", forwardedFor: "198.51.100.1");
        using var otherClient = await proxy.LoginAsync("nobody-12@boreas.test", "wrong-password-1234", forwardedFor: "198.51.100.2");
        using var spoofedFirstHop = await proxy.LoginAsync("nobody-13@boreas.test", "wrong-password-1234", forwardedFor: "198.51.100.2, 198.51.100.1");

        sameClient.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        otherClient.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        spoofedFirstHop.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests); // the last hop (added by nginx) counts
    }

    [Fact]
    public async Task UntrustedSource_IgnoresForwardedFor()
    {
        using var direct = factory.CreateApiClient("192.0.2.50");
        for (var i = 1; i <= 10; i++)
        {
            (await direct.LoginAsync($"nobody-{i}@boreas.test", "wrong-password-1234", forwardedFor: $"198.51.100.{100 + i}")).StatusCode
                .ShouldBe(HttpStatusCode.Unauthorized);
        }

        using var eleventh = await direct.LoginAsync("nobody-11@boreas.test", "wrong-password-1234", forwardedFor: "198.51.100.200");

        eleventh.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }
}
