using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Scorecard.Infrastructure.Persistence;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>
/// Spec 0011 (plan, Files to change): rolling back leaves no session whose end the release before cannot read, and going
/// forward again works. Its own factory: the schema moves under the API.
/// </summary>
[Trait("Category", "Integration")]
public class PasswordResetMigrationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Down_RemovesTheLinks_AndTranslatesTheReason_UpWorksAgain()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var derya = await factory.NewUserAsync();
        var (_, refresh, _) = await client.SignInAsync(derya.Email);
        (await client.CompleteResetAsync((await client.LinkedAsync(owner, derya.Id)).Token).StatusAsync()).ShouldBe(HttpStatusCode.NoContent);
        await client.LinkedAsync(owner, derya.Id);
        (await ReasonAsync()).ShouldBe("PasswordReset");
        await using var scope = factory.CreateScopeAs(null);
        var database = scope.ServiceProvider.GetRequiredService<ScorecardDbContext>().Database;

        await database.MigrateAsync("UserAccess", ct);
        (await factory.ScalarAsync<bool>("SELECT to_regclass('password_resets') IS NULL")).ShouldBeTrue();
        (await ReasonAsync()).ShouldBe("Logout");
        (await client.RefreshAsync(refresh)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        await database.MigrateAsync(ct);
        (await client.WorksAsync(await client.LinkedAsync(owner, derya.Id))).ShouldBeTrue();

        Task<string> ReasonAsync() => factory.ScalarAsync<string>("SELECT revoke_reason FROM sessions WHERE user_id = @u", ("u", derya.Id));
    }
}
