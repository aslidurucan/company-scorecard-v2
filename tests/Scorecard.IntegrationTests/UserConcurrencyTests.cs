using System.Net;
using Scorecard.Domain.Identity;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>
/// Spec 0009, AC-1, AC-2, AC-4, AC-5: a change and what runs beside it, in both orders. The order is the test's, not
/// luck: each request starts once the one before it waits for the same row.
/// </summary>
[Trait("Category", "Integration")]
public class UserConcurrencyTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SignInThenChange_TheNewSessionIsClosed(bool disable)
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var derya = await factory.NewUserAsync();

        var answers = await factory.UserInTurnAsync(derya.Id,
            () => client.LoginAsync(derya.Email, ApiFactory.SeedPassword), () => ChangeAsync(client, owner, derya.Id, disable));

        answers.Select(answer => answer.StatusCode).ShouldBe([HttpStatusCode.OK, HttpStatusCode.OK]);
        await ShouldBeClosedAsync(client, answers[0]);
        (await OpenSessionsAsync(derya.Id)).ShouldBe(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ChangeThenSignIn_TheSessionHasTheNewState(bool disable)
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var derya = await factory.NewUserAsync();

        var answers = await factory.UserInTurnAsync(derya.Id,
            () => ChangeAsync(client, owner, derya.Id, disable), () => client.LoginAsync(derya.Email, ApiFactory.SeedPassword));

        answers[0].StatusCode.ShouldBe(HttpStatusCode.OK);
        answers[1].StatusCode.ShouldBe(disable ? HttpStatusCode.Unauthorized : HttpStatusCode.OK);
        (await OpenSessionsAsync(derya.Id)).ShouldBe(disable ? 0 : 1);
        if (!disable)
        {
            var body = await answers[1].SignedInAsync();
            body.Profile.Role.ShouldBe("Finans");
            (await client.GetAsync("/api/customers", body.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.Forbidden); // the token carries the new role
        }
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task RefreshBesideAChange_LeavesNoOpenSession(bool disable, bool refreshFirst)
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var derya = await factory.NewUserAsync();
        var (_, refresh, _) = await client.SignInAsync(derya.Email);
        var session = await factory.ScalarAsync<Guid>("SELECT id FROM sessions WHERE user_id = @u", ("u", derya.Id));
        Func<Task<HttpResponseMessage>> change = () => ChangeAsync(client, owner, derya.Id, disable);
        Func<Task<HttpResponseMessage>> renew = () => client.RefreshAsync(refresh);

        var answers = await factory.InTurnAsync("sessions", "id", session, null, refreshFirst ? [renew, change] : [change, renew]);

        var (changed, refreshed) = refreshFirst ? (answers[1], answers[0]) : (answers[0], answers[1]);
        changed.StatusCode.ShouldBe(HttpStatusCode.OK);
        if (refreshed.StatusCode == HttpStatusCode.OK)
        {
            refreshFirst.ShouldBeTrue();
            await ShouldBeClosedAsync(client, refreshed);
        }
        else
        {
            refreshed.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        (await OpenSessionsAsync(derya.Id)).ShouldBe(0);
    }

    /// <summary>AC-4: two owners drop each other; one wins, the other's operation is refused and their session is over.</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task OwnersDroppingEachOther_ExactlyOneStays(bool disable, bool lowerIdFirst)
    {
        using var client = factory.CreateApiClient();
        var pair = new[] { await factory.NewUserAsync(Role.Sahip, "Ece Su"), await factory.NewUserAsync(Role.Sahip, "Can Ay") };
        // PostgreSQL's order of uuid is the text's; the first of the two is the row both requests lock first.
        pair = [.. pair.OrderBy(user => user.Id.ToString(), StringComparer.Ordinal)];
        var tokens = new[] { await client.TokenAsync(pair[0].Email), await client.TokenAsync(pair[1].Email) };
        Func<Task<HttpResponseMessage>> Drop(int actor) => () => ChangeAsync(client, tokens[actor], pair[1 - actor].Id, disable);
        var winner = lowerIdFirst ? 0 : 1;

        var answers = await factory.UserInTurnAsync(pair[0].Id, Drop(winner), Drop(1 - winner));

        answers.Select(answer => answer.StatusCode).ShouldBe([HttpStatusCode.OK, HttpStatusCode.Unauthorized]);
        (await answers[1].ProblemAsync()).Type.ShouldBe(UsersApi.SessionEndedType);
        (await factory.ScalarAsync<Guid>(
            "SELECT id FROM users WHERE id = ANY(@ids) AND role = 'sahip' AND disabled_at IS NULL", ("ids", pair.Select(user => user.Id).ToArray())))
            .ShouldBe(pair[winner].Id);
        (await factory.ScalarAsync<int>("SELECT version FROM users WHERE id = @id", ("id", pair[winner].Id))).ShouldBe(0);
        (await client.GetUsersAsync(tokens[1 - winner])).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.GetUsersAsync(tokens[winner])).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task InvitingBesideLosingOwnership_LeavesNoLink(bool renew, bool inviteFirst)
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var ece = await factory.NewUserAsync(Role.Sahip, "Ece Su");
        var eceToken = await client.TokenAsync(ece.Email);
        var others = await client.InvitedAsync(owner, "baskasinin@boreas.test");
        Func<Task<HttpResponseMessage>> invite = renew
            ? () => client.RenewAsync(eceToken, others.Id)
            : () => client.InviteAsync(eceToken, "ayni.anda@boreas.test");
        Func<Task<HttpResponseMessage>> drop = () => ChangeAsync(client, owner, ece.Id, disable: true);

        var answers = await factory.UserInTurnAsync(ece.Id, inviteFirst ? [invite, drop] : [drop, invite]);

        var (invited, dropped) = inviteFirst ? (answers[0], answers[1]) : (answers[1], answers[0]);
        dropped.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await factory.ScalarAsync<long>("SELECT count(*) FROM invitations WHERE issued_by_user_id = @u", ("u", ece.Id))).ShouldBe(0);
        if (inviteFirst)
        {
            invited.StatusCode.ShouldBe(renew ? HttpStatusCode.OK : HttpStatusCode.Created);
            var ready = await Task.FromResult(invited).ReadAsync<InvitationsApi.Ready>(invited.StatusCode);
            (await client.PreviewAsync(ready.Token).StatusAsync()).ShouldBe(HttpStatusCode.NotFound);
        }
        else
        {
            invited.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            (await client.PreviewAsync(others.Token).StatusAsync()).ShouldBe(HttpStatusCode.OK); // the other owner's link was not touched
        }
    }

    /// <summary>AC-6: two owners change one user from the same screen; the second sees a conflict.</summary>
    [Fact]
    public async Task TwoChangesOfOneUser_TheSecondIsStale()
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var ece = await client.TokenAsync((await factory.NewUserAsync(Role.Sahip, "Ece Su")).Email);
        var derya = await factory.NewUserAsync();

        var answers = await factory.UserInTurnAsync(derya.Id,
            () => client.ChangeRoleAsync(owner, derya.Id, "finans", 0), () => client.DisableAsync(ece, derya.Id, 0));

        answers[0].StatusCode.ShouldBe(HttpStatusCode.OK);
        await Task.FromResult(answers[1]).ShouldBeRefusedAsync(HttpStatusCode.Conflict, "urn:scorecard:users:stale");
        (await client.UserAsync(owner, derya.Id)).ShouldBe(derya with { Role = "Finans", RoleCode = "finans", Version = 1 });
    }

    private static Task<HttpResponseMessage> ChangeAsync(HttpClient client, string owner, Guid id, bool disable) =>
        disable ? client.DisableAsync(owner, id, 0) : client.ChangeRoleAsync(owner, id, "finans", 0);

    private static async Task ShouldBeClosedAsync(HttpClient client, HttpResponseMessage signedIn)
    {
        (await client.GetScorecardAsync((await signedIn.SignedInAsync()).AccessToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.RefreshAsync(signedIn.RefreshToken())).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private Task<long> OpenSessionsAsync(Guid userId) =>
        factory.ScalarAsync<long>("SELECT count(*) FROM sessions WHERE user_id = @u AND revoked_at IS NULL", ("u", userId));
}
