using System.Net;
using System.Net.Http.Json;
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
        // Spec 0009, AC-7: only the owner changes roles and access.
        ["POST /api/users/{id}/role"] = new[] { 200, 403, 403, 403 },
        ["POST /api/users/{id}/disable"] = new[] { 200, 403, 403, 403 },
        ["POST /api/users/{id}/enable"] = new[] { 200, 403, 403, 403 },
        // Spec 0011, AC-8: only the owner makes a password link; the link itself authenticates using it.
        ["POST /api/users/{id}/password-reset"] = new[] { 200, 403, 403, 403 },
        ["POST /api/password-resets/preview"] = Anonymous,
        ["POST /api/password-resets/complete"] = Anonymous,
        // Spec 0004, AC-6: Teklif. Sahip and Satış read and write, Finans reads, Görüntüleyici has nothing.
        ["GET /api/quotes"] = new[] { 200, 200, 200, 403 },
        ["GET /api/quotes/owners"] = new[] { 200, 200, 200, 403 },
        ["GET /api/quotes/{id}"] = new[] { 200, 200, 200, 403 },
        ["POST /api/quotes"] = new[] { 201, 201, 403, 403 },
        ["PUT /api/quotes/{id}/draft"] = new[] { 200, 200, 403, 403 },
        ["POST /api/quotes/{id}/send"] = new[] { 200, 200, 403, 403 },
        ["POST /api/quotes/{id}/revisions"] = new[] { 200, 200, 403, 403 },
        // Spec 0006, AC-11: closing a quote is writing it; İş is read by all but Görüntüleyici.
        ["POST /api/quotes/{id}/win"] = new[] { 200, 200, 403, 403 },
        ["POST /api/quotes/{id}/win/preview"] = new[] { 200, 200, 403, 403 },
        ["POST /api/quotes/{id}/lose"] = new[] { 200, 200, 403, 403 },
        ["POST /api/quotes/{id}/abandon"] = new[] { 200, 200, 403, 403 },
        ["GET /api/jobs"] = new[] { 200, 200, 200, 403 },
        ["GET /api/jobs/{id}"] = new[] { 200, 200, 200, 403 },
        ["GET /api/customers"] = new[] { 200, 200, 403, 403 },
        // Spec 0008, AC-7: the owner invites; the link itself authenticates previewing and accepting.
        ["POST /api/invitations"] = new[] { 201, 403, 403, 403 },
        ["GET /api/invitations/{id}"] = new[] { 200, 403, 403, 403 },
        ["POST /api/invitations/{id}/renew"] = new[] { 200, 403, 403, 403 },
        ["POST /api/invitations/{id}/cancel"] = new[] { 204, 403, 403, 403 },
        ["POST /api/invitations/preview"] = Anonymous,
        ["POST /api/invitations/accept"] = Anonymous,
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
        var satis = await client.TokenAsync("satis@boreas.test");
        var sahip = await client.TokenAsync("sahip@boreas.test");
        var job = (await client.WonAsync(satis)).Job.Id;
        var actual = new List<string>();
        var expected = new List<string>();
        foreach (var (role, index) in Roles.Select((role, index) => (role, index)))
        {
            var (token, _, _) = await client.SignInAsync($"{role}@boreas.test");
            foreach (var endpoint in Endpoints().Where(key => Expected.GetValueOrDefault(key) is int[]))
            {
                using var response = endpoint.Contains("/api/quotes", StringComparison.Ordinal) ? await SendQuoteRequestAsync(client, endpoint, token, satis)
                    : endpoint.Contains("/api/invitations", StringComparison.Ordinal) ? await SendInvitationRequestAsync(client, endpoint, token, sahip)
                    : endpoint.StartsWith("POST /api/users", StringComparison.Ordinal) ? await SendUserRequestAsync(client, endpoint, token, sahip)
                    : await client.GetAsync(endpoint.Split(' ')[1].Replace("{id}", (endpoint.Contains("/api/jobs", StringComparison.Ordinal) ? job : ownUser).ToString(), StringComparison.Ordinal), token);
                actual.Add($"{role} {endpoint} → {(int)response.StatusCode}");
                expected.Add($"{role} {endpoint} → {((int[])Expected[endpoint])[index]}");
            }
        }

        actual.ShouldBe(expected);
    }

    /// <summary>
    /// Spec 0010, PB-3: no endpoint but the anonymous ones answers without a session. The request is built here and
    /// carries no Authorization header at all.
    /// </summary>
    [Fact]
    public async Task EveryEndpoint_WithoutSession_Returns401()
    {
        using var client = factory.CreateApiClient();
        var endpoints = Endpoints().Where(key => Expected.GetValueOrDefault(key) is not Anonymous).ToList();
        var actual = new List<string>();
        foreach (var endpoint in endpoints)
        {
            var (method, path) = (new HttpMethod(endpoint.Split(' ')[0]), endpoint.Split(' ')[1]);
            using var request = new HttpRequestMessage(method, path.Replace("{id}", Guid.NewGuid().ToString(), StringComparison.Ordinal));
            if (method != HttpMethod.Get)
            {
                request.Content = JsonContent.Create(new { });
            }

            using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
            actual.Add($"{endpoint} → {(int)response.StatusCode}");
        }

        endpoints.ShouldNotBeEmpty();
        actual.ShouldBe(endpoints.Select(endpoint => $"{endpoint} → 401"));
    }

    /// <summary>
    /// A fresh quote of the Satış user's, in the state the endpoint needs: every role that may use the function sees
    /// it, so the answer is the matrix's and not a 404 or 409 of the data.
    /// </summary>
    private static async Task<HttpResponseMessage> SendQuoteRequestAsync(HttpClient client, string endpoint, string token, string satis)
    {
        var (method, path) = (new HttpMethod(endpoint.Split(' ')[0]), endpoint.Split(' ')[1]);
        var needsSent = new[] { "/revisions", "/win", "/win/preview", "/lose" }.Any(end => path.EndsWith(end, StringComparison.Ordinal));
        var quote = needsSent ? await client.SentAsync(satis) : await client.OpenedAsync(satis);
        object? body = path switch
        {
            _ when method == HttpMethod.Get => null,
            _ when path.Contains("/win", StringComparison.Ordinal) => new JobsApi.Plan { Version = quote.Version },
            _ when path.EndsWith("/lose", StringComparison.Ordinal) => new { version = quote.Version, reason = "FIYAT" },
            _ => new QuotesApi.Form { Version = quote.Version, Note = "not" },
        };
        return await client.SendJsonAsync(method, path.Replace("{id}", quote.Id.ToString(), StringComparison.Ordinal), body, token);
    }

    /// <summary>A fresh invitation of the owner's for every request, so the answer is the matrix's and not a 404 of the data.</summary>
    private static async Task<HttpResponseMessage> SendInvitationRequestAsync(HttpClient client, string endpoint, string token, string sahip)
    {
        var (method, path) = (new HttpMethod(endpoint.Split(' ')[0]), endpoint.Split(' ')[1]);
        if (!path.Contains("{id}", StringComparison.Ordinal))
        {
            return await client.InviteAsync(token, $"{Guid.NewGuid():N}@boreas.test");
        }

        var ready = await client.InvitedAsync(sahip, $"{Guid.NewGuid():N}@boreas.test");
        return await client.SendJsonAsync(method, path.Replace("{id}", ready.Id.ToString(), StringComparison.Ordinal), null, token);
    }

    /// <summary>A fresh user for every request, in the state the endpoint starts from and with the version it has (spec 0009).</summary>
    private async Task<HttpResponseMessage> SendUserRequestAsync(HttpClient client, string endpoint, string token, string sahip)
    {
        var user = await factory.NewUserAsync();
        if (endpoint.EndsWith("/enable", StringComparison.Ordinal))
        {
            user = await client.DisableAsync(sahip, user.Id, user.Version).ReadAsync<UsersApi.Detail>();
        }

        var path = endpoint.Split(' ')[1].Replace("{id}", user.Id.ToString(), StringComparison.Ordinal);
        return await client.SendJsonAsync(HttpMethod.Post, path, new { role = "finans", version = user.Version }, token);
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
