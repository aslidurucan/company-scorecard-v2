using System.Net;
using Scorecard.Domain.Identity;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0011, AC-1, AC-2 and AC-4: making a link, using it, and what ends with the old password.</summary>
[Trait("Category", "Integration")]
public class PasswordResetTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData(Role.Satis)]
    [InlineData(Role.Sahip)]
    public async Task OwnerMakesALink_ThePersonSetsAPassword_AndSignsInAsBefore(Role role)
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var derya = await factory.NewUserAsync(role);
        var quote = await client.OpenedAsync(await client.TokenAsync(derya.Email));

        var link = await client.LinkedAsync(owner, derya.Id);
        link.ExpiresAt.ShouldBe(ApiFactory.Now + TimeSpan.FromHours(24));
        (await client.PreviewResetAsync(link.Token).ReadAsync<PasswordResetsApi.Preview>())
            .ShouldBe(new PasswordResetsApi.Preview("Boreas Mühendislik", "Derya Akın", derya.Email));
        (await client.CompleteResetAsync(link.Token).StatusAsync()).ShouldBe(HttpStatusCode.NoContent);

        using var login = await client.LoginAsync(derya.Email, PasswordResetsApi.NewPassword);
        var session = await login.SignedInAsync();
        session.Profile.Role.ShouldBe(role.DisplayName());
        (await client.DetailAsync(session.AccessToken, quote.Id)).Owner.ShouldBe("Derya Akın");
        (await client.UserAsync(owner, derya.Id)).ShouldBe(derya with { Version = 1 }); // the same person, and no pending link
    }

    /// <summary>AC-2: refused by the server too, not only hidden on the screen.</summary>
    [Fact]
    public async Task ForOneselfOrADisabledUser_IsRefused()
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var derya = await factory.NewUserAsync();
        (await client.DisableAsync(owner, derya.Id, 0).StatusAsync()).ShouldBe(HttpStatusCode.OK);
        var self = await client.UserAsync(owner, await factory.UserIdAsync("sahip@boreas.test"));
        var before = await factory.AccessSnapshotAsync();

        await client.ResetLinkAsync(owner, self.Id, self.Version).ShouldBeRefusedAsync(HttpStatusCode.Conflict, "urn:scorecard:users:invalid-state");
        await client.ResetLinkAsync(owner, derya.Id, 1).ShouldBeRefusedAsync(HttpStatusCode.Conflict, "urn:scorecard:users:invalid-state");

        (await factory.AccessSnapshotAsync()).ShouldBe(before);
    }

    [Fact]
    public async Task UntilItIsUsed_TheOldPasswordAndSessionsWork()
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var derya = await factory.NewUserAsync();
        var (token, refresh, _) = await client.SignInAsync(derya.Email);

        var link = await client.LinkedAsync(owner, derya.Id);

        (await client.GetScorecardAsync(token)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.RefreshAsync(refresh)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.LoginAsync(derya.Email, ApiFactory.SeedPassword)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.WorksAsync(link)).ShouldBeTrue(); // signing in with the old password does not end the link
    }

    /// <summary>AC-2: what the owner's screen showed is not what there is now.</summary>
    [Fact]
    public async Task FromAnOldScreen_NothingIsMade_AndThePendingLinkIsShown()
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var derya = await factory.NewUserAsync();
        (await client.UserAsync(owner, derya.Id)).PasswordReset.ShouldBeNull();
        var link = await client.LinkedAsync(owner, derya.Id);
        var pending = (await client.UserAsync(owner, derya.Id)).PasswordReset.ShouldNotBeNull();
        pending.ExpiresAt.ShouldBe(link.ExpiresAt);

        foreach (var (version, seen) in new (int?, Guid?)[] { (0, null), (0, Guid.NewGuid()), (7, pending.Id), (null, pending.Id) })
        {
            await client.ResetLinkAsync(owner, derya.Id, version, seen).ShouldBeRefusedAsync(HttpStatusCode.Conflict, "urn:scorecard:users:stale");
        }

        (await client.WorksAsync(link)).ShouldBeTrue();
        factory.Clock.Advance(TimeSpan.FromHours(24));
        var later = await client.TokenAsync("sahip@boreas.test");
        (await client.UserAsync(later, derya.Id)).PasswordReset.ShouldBeNull(); // expired: not shown, and no obstacle
        (await client.ResetLinkAsync(later, derya.Id).StatusAsync()).ShouldBe(HttpStatusCode.OK);
    }

    /// <summary>AC-4: two browsers are out at their next request, and only the new password signs in.</summary>
    [Fact]
    public async Task Completed_EverySessionEnds_AndTheOldPasswordIsRefused()
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var derya = await factory.NewUserAsync();
        var browsers = new[] { await client.SignInAsync(derya.Email), await client.SignInAsync(derya.Email) };
        var link = await client.LinkedAsync(owner, derya.Id);

        (await client.CompleteResetAsync(link.Token).StatusAsync()).ShouldBe(HttpStatusCode.NoContent);

        foreach (var (token, refresh, _) in browsers)
        {
            (await client.GetScorecardAsync(token)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            (await client.RefreshAsync(refresh)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        (await client.LoginAsync(derya.Email, ApiFactory.SeedPassword)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.LoginAsync(derya.Email, PasswordResetsApi.NewPassword)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetUsersAsync(owner)).StatusCode.ShouldBe(HttpStatusCode.OK); // no one else's
    }

    /// <summary>AC-4: the lock goes, and so do failures that have not locked the account yet (the lock clears them itself).</summary>
    [Theory]
    [InlineData(5, true)]
    [InlineData(4, false)]
    public async Task FailuresBefore_DoNotCountAgainstTheNewPassword(int failures, bool locked)
    {
        using var client = factory.CreateApiClient();
        using var guesser = factory.CreateApiClient("198.51.100.40");
        var owner = await client.TokenAsync("sahip@boreas.test");
        var derya = await factory.NewUserAsync();
        for (var i = 0; i < failures; i++)
        {
            (await guesser.LoginAsync(derya.Email, "yanlis-parola-1")).Dispose();
        }

        if (locked) // signing in would clear the failures
        {
            (await client.LoginAsync(derya.Email, ApiFactory.SeedPassword)).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        }

        var link = await client.LinkedAsync(owner, derya.Id);

        (await client.CompleteResetAsync(link.Token).StatusAsync()).ShouldBe(HttpStatusCode.NoContent);

        for (var i = 0; i < 4; i++)
        {
            (await guesser.LoginAsync(derya.Email, "yanlis-parola-1")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        (await client.LoginAsync(derya.Email, PasswordResetsApi.NewPassword)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
