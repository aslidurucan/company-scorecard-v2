using System.Net;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0009, AC-2: a closed access is closed at once, and the sign-in page does not tell it from a wrong password.</summary>
[Trait("Category", "Integration")]
public class UserDisableTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private const string Wrong = "wrong-password-1234";

    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Disabled_IsOutEverywhere_AndComesBackWithTheOldPasswordAndRole()
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var derya = await factory.NewUserAsync();
        var first = await client.SignInAsync(derya.Email);
        var second = await client.SignInAsync(derya.Email);

        (await client.DisableAsync(owner, derya.Id, 0).ReadAsync<UsersApi.Detail>()).ShouldBe(derya with { Status = "disabled", Version = 1 });

        foreach (var (token, refresh, _) in new[] { first, second })
        {
            (await client.GetScorecardAsync(token)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            (await client.RefreshAsync(refresh)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        (await client.LoginAsync(derya.Email, ApiFactory.SeedPassword)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.UserRowsAsync(owner)).Single(row => row.Id == derya.Id).Status.ShouldBe("disabled");

        (await client.EnableAsync(owner, derya.Id, 1).ReadAsync<UsersApi.Detail>()).ShouldBe(derya with { Version = 2 });
        (await client.GetScorecardAsync(first.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.RefreshAsync(second.RefreshToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.SignInAsync(derya.Email)).Body.Profile.Role.ShouldBe("Satış");
    }

    /// <summary>Five tries each, one with the right password of a disabled user and one with a wrong one: every answer byte for byte the same.</summary>
    [Fact]
    public async Task DisabledSignIn_AnswersAndLocksLikeAWrongPassword()
    {
        using var client = factory.CreateApiClient();
        using var disabledClient = factory.CreateApiClient("203.0.113.41");
        using var wrongClient = factory.CreateApiClient("203.0.113.42");
        var owner = await client.TokenAsync("sahip@boreas.test");
        var (disabled, active) = (await factory.NewUserAsync(), await factory.NewUserAsync());
        (await client.DisableAsync(owner, disabled.Id, 0).StatusAsync()).ShouldBe(HttpStatusCode.OK);

        for (var attempt = 1; attempt <= 6; attempt++)
        {
            var calls = factory.PasswordVerifier.Calls;
            var right = await disabledClient.LoginAsync(disabled.Email, ApiFactory.SeedPassword).AnswerAsync();
            var callsForRight = factory.PasswordVerifier.Calls - calls;
            var wrong = await wrongClient.LoginAsync(active.Email, Wrong).AnswerAsync();

            right.ShouldBe(wrong, $"attempt {attempt}");
            right.ShouldStartWith(attempt < 5 ? "401" : "429");
            (factory.PasswordVerifier.Calls - calls - callsForRight).ShouldBe(callsForRight);
        }

        (await DetailsAsync(disabled.Id)).ShouldBe(string.Join(',', Enumerable.Repeat("user-disabled", 5)) + ",locked");
        (await DetailsAsync(active.Id)).ShouldBe(string.Join(',', Enumerable.Repeat("invalid-credentials", 5)) + ",locked");
    }

    [Fact]
    public async Task DisabledUser_KeepsTheRole_AndTheEmailIsTaken()
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var derya = await factory.NewUserAsync();
        await client.EnableAsync(owner, derya.Id, 0).ShouldBeRefusedAsync(HttpStatusCode.Conflict, "urn:scorecard:users:invalid-state");
        (await client.DisableAsync(owner, derya.Id, 0).StatusAsync()).ShouldBe(HttpStatusCode.OK);
        var before = await factory.AccessSnapshotAsync();

        await client.ChangeRoleAsync(owner, derya.Id, "finans", 1).ShouldBeRefusedAsync(HttpStatusCode.Conflict, "urn:scorecard:users:invalid-state");
        await client.DisableAsync(owner, derya.Id, 1).ShouldBeRefusedAsync(HttpStatusCode.Conflict, "urn:scorecard:users:invalid-state");
        (await client.InviteAsync(owner, derya.Email).ReadAsync<QuotesApi.Refused>(HttpStatusCode.BadRequest))
            .Errors.ShouldBe(new Dictionary<string, string> { ["email"] = "already-member" });

        (await factory.AccessSnapshotAsync()).ShouldBe(before);
    }

    private Task<string> DetailsAsync(Guid userId) => factory.ScalarAsync<string>(
        "SELECT string_agg(detail, ',' ORDER BY id) FROM event_log WHERE user_id = @u AND type = 'LoginFailed'", ("u", userId));
}
