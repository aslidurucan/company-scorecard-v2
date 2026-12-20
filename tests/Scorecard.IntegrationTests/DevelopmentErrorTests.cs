using System.Net;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>
/// Spec 0002 (plan L-6): compose runs the API in Development; a forced 500 there still carries no stack
/// trace, exception text or internal type name (docs/security.md, Input &amp; output).
/// </summary>
[Trait("Category", "Integration")]
public class DevelopmentErrorTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task ForcedServerError_InDevelopment_LeaksNoInternals()
    {
        using var client = factory.CreateApiClient();
        var (accessToken, _, _) = await client.SignInAsync("sahip@boreas.test");
        using var request = new HttpRequestMessage(HttpMethod.Get, "/__test/throw");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Accept.ParseAdd("application/json");

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        body.ShouldNotContain("internal-detail");
        body.ShouldNotContain("Npgsql");
        body.ShouldNotContain("Scorecard.Secret");
        body.ShouldNotContain("InvalidOperationException");
        body.ShouldNotContain(" at ");
    }
}
