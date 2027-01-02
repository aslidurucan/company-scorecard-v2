using System.Net;
using Scorecard.Domain.Identity;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0009, AC-1 and AC-6: a new role applies at once, in every browser; a change from an old screen does not.</summary>
[Trait("Category", "Integration")]
public class UserRoleTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task NewRole_ClosesEverySession_AndAppliesAtTheNextSignIn()
    {
        using var client = factory.CreateApiClient();
        using var other = factory.CreateApiClient("203.0.113.31");
        var owner = await client.TokenAsync("sahip@boreas.test");
        var derya = await factory.NewUserAsync();
        var first = await client.SignInAsync(derya.Email);
        var second = await other.SignInAsync(derya.Email);

        var saved = await client.ChangeRoleAsync(owner, derya.Id, "finans", 0).ReadAsync<UsersApi.Detail>();

        saved.ShouldBe(derya with { Role = "Finans", RoleCode = "finans", Version = 1 });
        (await client.UserAsync(owner, derya.Id)).ShouldBe(saved);
        foreach (var (token, refresh, _) in new[] { first, second })
        {
            (await client.GetScorecardAsync(token)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            (await client.RefreshAsync(refresh)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        var (again, _, signedIn) = await client.SignInAsync(derya.Email);
        signedIn.Profile.Role.ShouldBe("Finans");
        (await client.GetAsync("/api/jobs", again)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetAsync("/api/customers", again)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await client.GetScorecardAsync(owner)).StatusCode.ShouldBe(HttpStatusCode.OK); // only the changed user is signed out
    }

    [Fact]
    public async Task SameRole_KeepsTheSession_AndWritesNothing()
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var derya = await factory.NewUserAsync();
        var (token, _, _) = await client.SignInAsync(derya.Email);
        var before = await factory.AccessSnapshotAsync();

        (await client.ChangeRoleAsync(owner, derya.Id, "satis", 0).ReadAsync<UsersApi.Detail>()).ShouldBe(derya);

        (await client.GetScorecardAsync(token)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await factory.AccessSnapshotAsync()).ShouldBe(before);
    }

    [Fact]
    public async Task OldVersion_Or_BadRole_ChangesNothing()
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var derya = await factory.NewUserAsync();
        (await client.ChangeRoleAsync(owner, derya.Id, "finans", 0).StatusAsync()).ShouldBe(HttpStatusCode.OK);
        var (token, _, _) = await client.SignInAsync(derya.Email);
        var before = await factory.AccessSnapshotAsync();

        await client.ChangeRoleAsync(owner, derya.Id, "goruntuleyici", 0).ShouldBeRefusedAsync(HttpStatusCode.Conflict, "urn:scorecard:users:stale");
        await client.ChangeRoleAsync(owner, derya.Id, "goruntuleyici", null).ShouldBeRefusedAsync(HttpStatusCode.Conflict, "urn:scorecard:users:stale");
        await client.DisableAsync(owner, derya.Id, 0).ShouldBeRefusedAsync(HttpStatusCode.Conflict, "urn:scorecard:users:stale");
        (await client.ChangeRoleAsync(owner, derya.Id, "yonetici", 1).ReadAsync<QuotesApi.Refused>(HttpStatusCode.BadRequest))
            .Errors.ShouldBe(new Dictionary<string, string> { ["role"] = "unknown" });

        (await factory.AccessSnapshotAsync()).ShouldBe(before);
        (await client.GetScorecardAsync(token)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    /// <summary>AC-4: a request made by hand cannot change one's own role or access either.</summary>
    [Fact]
    public async Task OwnRecord_IsRefused()
    {
        using var client = factory.CreateApiClient();
        var ece = await factory.NewUserAsync(Role.Sahip, "Ece Su");
        var token = await client.TokenAsync(ece.Email);
        (await client.UserAsync(token, ece.Id)).IsSelf.ShouldBeTrue();
        var before = await factory.AccessSnapshotAsync();

        await client.ChangeRoleAsync(token, ece.Id, "satis", 0).ShouldBeRefusedAsync(HttpStatusCode.Conflict, "urn:scorecard:users:invalid-state");
        await client.DisableAsync(token, ece.Id, 0).ShouldBeRefusedAsync(HttpStatusCode.Conflict, "urn:scorecard:users:invalid-state");

        (await factory.AccessSnapshotAsync()).ShouldBe(before);
        (await client.GetScorecardAsync(token)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
