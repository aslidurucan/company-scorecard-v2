using System.Net;
using System.Net.Http.Json;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0003, AC-1…AC-4: Ayarlar → Kullanıcılar over HTTP, with real sessions (JWT path, plan L-4).</summary>
[Trait("Category", "Integration")]
public class UsersEndpointTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private sealed record Row(Guid Id, string Name, string Email, string Role);

    private sealed record Detail(Guid Id, string Name, string Email, string Role, string OrganizationName);

    [Fact]
    public async Task List_ReturnsOwnOrganizationInOrder()
    {
        using var client = factory.CreateApiClient();
        var (token, _, _) = await client.SignInAsync("sahip@boreas.test");

        using var response = await client.GetUsersAsync(token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var rows = (await response.Content.ReadFromJsonAsync<List<Row>>(TestContext.Current.CancellationToken))!;
        rows.Select(row => (row.Name, row.Email, row.Role)).ShouldBe(
        [
            ("Selim Boreas", "sahip@boreas.test", "Sahip"),
            ("Derya Akın", "satis@boreas.test", "Satış"),
            ("Emre Yılmaz", "finans@boreas.test", "Finans"),
            ("Gül Ilgaz", "goruntuleyici@boreas.test", "Görüntüleyici"),
        ]);
    }

    [Fact]
    public async Task KuzeyOwner_NeverSeesBoreas()
    {
        using var client = factory.CreateApiClient();
        var (token, _, _) = await client.SignInAsync("sahip@kuzey.test");
        string[] boreasIds = [.. await Task.WhenAll(
            new[] { "sahip", "satis", "finans", "goruntuleyici" }.Select(role => factory.UserIdAsync($"{role}@boreas.test")))
            .ContinueWith(task => task.Result.Select(id => id.ToString()))];

        using var response = await client.GetUsersAsync(token);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var rows = System.Text.Json.JsonSerializer.Deserialize<List<Row>>(body, System.Text.Json.JsonSerializerOptions.Web)!;
        rows.Select(row => row.Email).ShouldBe(["sahip@kuzey.test", "satis@kuzey.test", "finans@kuzey.test", "goruntuleyici@kuzey.test"]);
        body.ShouldNotContain("boreas", Case.Insensitive);
        foreach (var name in new[] { "Selim", "Derya", "Emre", "Gül" })
        {
            body.ShouldNotContain(name);
        }

        foreach (var id in boreasIds)
        {
            body.ShouldNotContain(id, Case.Insensitive);
        }
    }

    [Fact]
    public async Task Detail_OwnUser_ReturnsFields()
    {
        using var client = factory.CreateApiClient();
        var (token, _, _) = await client.SignInAsync("sahip@boreas.test");
        var id = await factory.UserIdAsync("finans@boreas.test");

        using var response = await client.GetUserAsync(token, id.ToString());

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<Detail>(TestContext.Current.CancellationToken))
            .ShouldBe(new Detail(id, "Emre Yılmaz", "finans@boreas.test", "Finans", "Boreas Mühendislik"));
    }

    /// <summary>Another organization's, a missing and a malformed id: status, body bytes and every header equal (M-2).</summary>
    [Fact]
    public async Task Detail_OtherOrganization_SameAsMissingAndMalformed()
    {
        using var client = factory.CreateApiClient();
        var (token, _, _) = await client.SignInAsync("sahip@boreas.test");
        var kuzeyUser = await factory.UserIdAsync("satis@kuzey.test");

        var other = await SnapshotAsync(await client.GetUserAsync(token, kuzeyUser.ToString()));
        var missing = await SnapshotAsync(await client.GetUserAsync(token, Guid.NewGuid().ToString()));
        var malformed = await SnapshotAsync(await client.GetUserAsync(token, "bu-bir-kimlik-degil"));

        other.Status.ShouldBe(HttpStatusCode.NotFound);
        other.Body.ShouldBe("""{"type":"urn:scorecard:not-found","title":"Bulunamadı","status":404}""");
        missing.ShouldBe(other);
        malformed.ShouldBe(other);
    }

    [Theory]
    [InlineData("satis@boreas.test")]
    [InlineData("finans@boreas.test")]
    [InlineData("goruntuleyici@boreas.test")]
    public async Task NonOwnerRoles_Get403_ForAnyId(string email)
    {
        using var client = factory.CreateApiClient();
        var (token, _, _) = await client.SignInAsync(email);
        var own = await factory.UserIdAsync("sahip@boreas.test");
        var other = await factory.UserIdAsync("sahip@kuzey.test");

        var list = await SnapshotAsync(await client.GetUsersAsync(token));
        var details = new[]
        {
            await SnapshotAsync(await client.GetUserAsync(token, own.ToString())),
            await SnapshotAsync(await client.GetUserAsync(token, other.ToString())),
            await SnapshotAsync(await client.GetUserAsync(token, Guid.NewGuid().ToString())),
            await SnapshotAsync(await client.GetUserAsync(token, "bozuk")),
        };

        list.Status.ShouldBe(HttpStatusCode.Forbidden);
        list.Body.ShouldBe("""{"type":"urn:scorecard:authz:forbidden","title":"Yetki yok","status":403}""");
        details.ShouldAllBe(detail => detail == list); // says nothing about the record (Req 4)
    }

    [Fact]
    public async Task NoSession_Gets401()
    {
        using var client = factory.CreateApiClient();

        using var list = await client.GetUsersAsync(null);
        using var detail = await client.GetUserAsync(null, Guid.NewGuid().ToString());

        list.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        detail.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    /// <summary>Plan 0003, L-5: the exception handler clears headers; the security headers survive on 403 and 404.</summary>
    [Fact]
    public async Task ForbiddenAndNotFound_KeepSecurityHeaders()
    {
        using var client = factory.CreateApiClient();
        var (owner, _, _) = await client.SignInAsync("sahip@boreas.test");
        var (seller, _, _) = await client.SignInAsync("satis@boreas.test");

        using var notFound = await client.GetUserAsync(owner, Guid.NewGuid().ToString());
        using var forbidden = await client.GetUsersAsync(seller);

        foreach (var response in new[] { notFound, forbidden })
        {
            response.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
            response.Headers.GetValues("Referrer-Policy").ShouldBe(["no-referrer"]);
            response.Headers.CacheControl!.NoStore.ShouldBeTrue();
            response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        }
    }

    private sealed record Snapshot(HttpStatusCode Status, string Body, string Headers);

    private static async Task<Snapshot> SnapshotAsync(HttpResponseMessage response)
    {
        using (response)
        {
            var headers = string.Join('\n', response.Headers.Concat(response.Content.Headers)
                .OrderBy(header => header.Key, StringComparer.Ordinal)
                .Select(header => $"{header.Key}: {string.Join(",", header.Value)}"));
            return new Snapshot(response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), headers);
        }
    }
}
