using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Scorecard.Domain.Identity;
using Scorecard.Infrastructure.Persistence;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>
/// Spec 0009, AC-5 and plan, Risks: invitations of the release before get their maker from the event log, and the release
/// does not roll back while a user is disabled. Its own factory: the schema moves under the API.
/// </summary>
[Trait("Category", "Integration")]
public class UserAccessMigrationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Before = "Invitations";

    private const string Issuers = "SELECT coalesce(string_agg(concat(email, '=', issued_by_user_id), ';' ORDER BY email), '') FROM invitations";

    [Fact]
    public async Task UpFillsInTheMaker_DownRefusesWhileAUserIsDisabled()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var ownerId = await factory.UserIdAsync("sahip@boreas.test");
        var ece = await factory.NewUserAsync(Role.Sahip, "Ece Su");
        var eceToken = await client.TokenAsync(ece.Email);
        await client.InvitedAsync(eceToken, "a@boreas.test");
        await client.RenewAsync(owner, (await client.InvitedAsync(eceToken, "b@boreas.test")).Id).ReadAsync<InvitationsApi.Ready>();
        await client.RenewAsync(eceToken, (await client.InvitedAsync(owner, "c@boreas.test")).Id).ReadAsync<InvitationsApi.Ready>();
        await OperatorCommandTests.RunAsync(factory, "open-organization", "--name", "İnci", "--owner-name", "Ayşe Şahin", "--owner-email", "d@inci.test");
        var expected = $"a@boreas.test={ece.Id};b@boreas.test={ownerId};c@boreas.test={ece.Id};d@inci.test=";
        (await factory.ScalarAsync<string>(Issuers)).ShouldBe(expected);
        // One session ended by each reason the release before does not know.
        var derya = await factory.NewUserAsync();
        await client.TokenAsync(derya.Email);
        (await client.ChangeRoleAsync(owner, derya.Id, "finans", 0).StatusAsync()).ShouldBe(HttpStatusCode.OK);
        await client.TokenAsync(derya.Email);
        (await client.DisableAsync(owner, derya.Id, 1).StatusAsync()).ShouldBe(HttpStatusCode.OK);
        (await client.EnableAsync(owner, derya.Id, 2).StatusAsync()).ShouldBe(HttpStatusCode.OK);
        (await ReasonsAsync(derya.Id)).ShouldBe("RoleChanged,UserDisabled");
        await using var scope = factory.CreateScopeAs(null);
        var database = scope.ServiceProvider.GetRequiredService<ScorecardDbContext>().Database;

        await database.MigrateAsync(Before, ct);
        (await factory.ScalarAsync<long>(
            "SELECT count(*) FROM information_schema.columns WHERE column_name IN ('disabled_at', 'issued_by_user_id') OR (table_name = 'users' AND column_name = 'version')"))
            .ShouldBe(0);
        (await ReasonsAsync(derya.Id)).ShouldBe("Logout,Logout"); // or its refresh would fail instead of answering 401
        await database.MigrateAsync(ct);
        (await factory.ScalarAsync<string>(Issuers)).ShouldBe(expected);

        (await client.DisableAsync(owner, ece.Id, 0).StatusAsync()).ShouldBe(HttpStatusCode.OK);
        (await Should.ThrowAsync<Npgsql.PostgresException>(() => database.MigrateAsync(Before, ct))).MessageText.ShouldContain("disabled users exist");
        await database.MigrateAsync(ct); // the migrations after this one were rolled back before the refusal (plan 0011, A-1)
        (await client.UserAsync(owner, ece.Id)).Status.ShouldBe("disabled");
    }

    private Task<string> ReasonsAsync(Guid userId) => factory.ScalarAsync<string>(
        "SELECT string_agg(revoke_reason, ',' ORDER BY revoke_reason) FROM sessions WHERE user_id = @u", ("u", userId));
}
