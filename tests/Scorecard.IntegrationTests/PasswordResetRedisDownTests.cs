using System.Net;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>
/// Spec 0011, AC-4: the session store goes away while a new password is being saved → 503, the old password stays and the
/// same link works later. Redis is paused while the request waits for the user's row: earlier the limit would refuse it.
/// </summary>
[Trait("Category", "Integration")]
public class PasswordResetRedisDownTests
{
    [Fact]
    public async Task RedisGoneWhileSaving_Answers503_ChangesNothing_AndTheLinkStillWorks()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory { ProductRedisLimits = true };
        await factory.InitializeAsync();
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");

        // With a session its mark cannot be removed; without one only the account's lock is left to fail.
        foreach (var signedIn in new[] { true, false })
        {
            var derya = await factory.NewUserAsync();
            var (token, refresh) = (string.Empty, string.Empty);
            if (signedIn)
            {
                (token, refresh, _) = await client.SignInAsync(derya.Email);
            }

            var link = await client.LinkedAsync(owner, derya.Id);
            var before = await factory.AccessSnapshotAsync();

            var answers = await factory.InTurnAsync("users", "id", derya.Id, () => factory.Redis.PauseAsync(ct), () => client.CompleteResetAsync(link.Token));
            // The limit cannot be checked: refused, whatever the link.
            await client.PreviewResetAsync(link.Token).ShouldBeRefusedAsync(HttpStatusCode.ServiceUnavailable, "urn:scorecard:unavailable");
            await factory.Redis.UnpauseAsync(ct);

            await Task.FromResult(answers[0]).ShouldBeRefusedAsync(HttpStatusCode.ServiceUnavailable, "urn:scorecard:unavailable");
            (await factory.AccessSnapshotAsync()).ShouldBe(before);

            for (var tries = 0; await client.GetScorecardAsync(owner).StatusAsync() != HttpStatusCode.OK; tries++)
            {
                tries.ShouldBeLessThan(100, "Redis should answer again");
                await Task.Delay(100, ct);
            }

            (await client.LoginAsync(derya.Email, ApiFactory.SeedPassword)).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await client.CompleteResetAsync(link.Token).StatusAsync()).ShouldBe(HttpStatusCode.NoContent);
            (await client.LoginAsync(derya.Email, PasswordResetsApi.NewPassword)).StatusCode.ShouldBe(HttpStatusCode.OK);
            if (signedIn)
            {
                (await client.GetScorecardAsync(token)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
                (await client.RefreshAsync(refresh)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            }
        }
    }
}
