using System.Net;
using Scorecard.Domain.Identity;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>
/// Spec 0009, AC-1: the session store goes away in the middle of a change → 503 and nothing is changed; when it is back,
/// trying again completes it. Redis is paused while the request waits for the user's row: earlier it would already fail
/// at the caller's own session check.
/// </summary>
[Trait("Category", "Integration")]
public class UserRedisDownTests
{
    [Fact]
    public async Task RedisGoneDuringAChange_Answers503_ChangesNothing_AndARetryCompletesIt()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory { ProductRedisLimits = true };
        await factory.InitializeAsync();
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var ece = await factory.NewUserAsync(Role.Sahip, "Ece Su");
        var (token, refresh, _) = await client.SignInAsync(ece.Email);
        await client.InvitedAsync(token, "kalan@boreas.test");
        var before = await factory.AccessSnapshotAsync();

        foreach (var change in new Func<Task<HttpResponseMessage>>[]
                 {
                     () => client.ChangeRoleAsync(owner, ece.Id, "satis", 0),
                     () => client.DisableAsync(owner, ece.Id, 0),
                 })
        {
            var answers = await factory.InTurnAsync("users", "id", ece.Id, () => factory.Redis.PauseAsync(ct), change);
            await factory.Redis.UnpauseAsync(ct);

            await Task.FromResult(answers[0]).ShouldBeRefusedAsync(HttpStatusCode.ServiceUnavailable, "urn:scorecard:unavailable");
            (await factory.AccessSnapshotAsync()).ShouldBe(before);
            await BackAsync(client, owner);
        }

        (await client.ChangeRoleAsync(owner, ece.Id, "satis", 0).ReadAsync<UsersApi.Detail>()).RoleCode.ShouldBe("satis");
        (await client.GetScorecardAsync(token)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.RefreshAsync(refresh)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await factory.ScalarAsync<long>("SELECT count(*) FROM invitations")).ShouldBe(0);
    }

    /// <summary>The mark comes before the commit, so a sign-in that cannot be marked opens no session at all.</summary>
    [Fact]
    public async Task RedisGoneDuringSignIn_Answers503_AndOpensNoSession()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory { ProductRedisLimits = true };
        await factory.InitializeAsync();
        using var client = factory.CreateApiClient();
        var derya = await factory.NewUserAsync();

        var answers = await factory.InTurnAsync(
            "users", "id", derya.Id, () => factory.Redis.PauseAsync(ct), () => client.LoginAsync(derya.Email, ApiFactory.SeedPassword));
        await factory.Redis.UnpauseAsync(ct);

        await Task.FromResult(answers[0]).ShouldBeRefusedAsync(HttpStatusCode.ServiceUnavailable, "urn:scorecard:unavailable");
        (await factory.ScalarAsync<long>("SELECT count(*) FROM sessions WHERE user_id = @u", ("u", derya.Id))).ShouldBe(0);
    }

    private static async Task BackAsync(HttpClient client, string token)
    {
        for (var tries = 0; await client.GetScorecardAsync(token).StatusAsync() != HttpStatusCode.OK; tries++)
        {
            tries.ShouldBeLessThan(100, "Redis should answer again");
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }
    }
}
