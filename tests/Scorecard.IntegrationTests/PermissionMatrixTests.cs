using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>
/// Spec 0003, AC-5: every endpoint the app maps, tried with all four roles, answers as the matrix says. The
/// expected table lives here; an endpoint missing from it turns this test red (Req 3: allowlist).
/// </summary>
[Trait("Category", "Integration")]
public class PermissionMatrixTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private const string Anonymous = "anonymous";

    private static readonly string[] Roles = ["sahip", "satis", "finans", "goruntuleyici"];

    /// <summary>"METHOD pattern" → the status per role, in <see cref="Roles"/> order; or anonymous.</summary>
    private static readonly Dictionary<string, object> Expected = new(StringComparer.Ordinal)
    {
        ["GET /api/scorecard"] = new[] { 200, 200, 200, 200 },          // Karne: okuma, all roles
        ["GET /api/users"] = new[] { 200, 403, 403, 403 },               // Ayarlar / Kullanıcılar: Sahip okuma
        ["GET /api/users/{id}"] = new[] { 200, 403, 403, 403 },
        ["POST /api/auth/login"] = Anonymous,
        ["POST /api/auth/refresh"] = Anonymous,
        ["POST /api/auth/logout"] = Anonymous,
        ["* /health"] = Anonymous,
    };

    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public void EveryEndpoint_IsInTheTable()
    {
        Endpoints().Where(key => !Expected.ContainsKey(key)).ShouldBeEmpty("an endpoint without a row in the matrix");
        Expected.Keys.Where(key => !Endpoints().Contains(key)).ShouldBeEmpty("a row without an endpoint");
    }

    [Fact]
    public async Task EveryEndpoint_MatchesMatrix()
    {
        var ownUser = await factory.UserIdAsync("goruntuleyici@boreas.test");
        using var client = factory.CreateApiClient();
        var actual = new List<string>();
        var expected = new List<string>();
        foreach (var (role, index) in Roles.Select((role, index) => (role, index)))
        {
            var (token, _, _) = await client.SignInAsync($"{role}@boreas.test");
            foreach (var endpoint in Endpoints().Where(key => Expected.GetValueOrDefault(key) is int[]))
            {
                var path = endpoint.Split(' ')[1].Replace("{id}", ownUser.ToString(), StringComparison.Ordinal);
                using var response = await client.GetAsync(path, token);
                actual.Add($"{role} {endpoint} → {(int)response.StatusCode}");
                expected.Add($"{role} {endpoint} → {((int[])Expected[endpoint])[index]}");
            }
        }

        actual.ShouldBe(expected);
    }

    private List<string> Endpoints()
    {
        _ = factory.Server;
        return
        [
            .. factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
                .SelectMany(endpoint => (endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["*"])
                    .Select(method => $"{method} {endpoint.RoutePattern.RawText}"))
                .Distinct()
                .Order(StringComparer.Ordinal),
        ];
    }
}
