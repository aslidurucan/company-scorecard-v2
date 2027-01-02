using System.Net;
using Scorecard.Domain.Identity;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>
/// Spec 0011, AC-2 and AC-4 to AC-6: a link being made or used and what runs beside it, in both orders. The order is the
/// test's, not luck: each request starts once the one before it waits for the same row.
/// </summary>
[Trait("Category", "Integration")]
public class PasswordResetConcurrencyTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    /// <summary>AC-2: two owners from the same screen; one link is left and the second owner sees a conflict.</summary>
    [Fact]
    public async Task TwoOwnersMakingALink_OneIsLeft()
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var ece = await client.TokenAsync((await factory.NewUserAsync(Role.Sahip, "Ece Su")).Email);
        var derya = await factory.NewUserAsync();

        var answers = await factory.UserInTurnAsync(derya.Id, () => client.ResetLinkAsync(owner, derya.Id), () => client.ResetLinkAsync(ece, derya.Id));

        var link = await Task.FromResult(answers[0]).ReadAsync<PasswordResetsApi.Ready>();
        await Task.FromResult(answers[1]).ShouldBeRefusedAsync(HttpStatusCode.Conflict, "urn:scorecard:users:stale");
        (await factory.ScalarAsync<long>("SELECT count(*) FROM password_resets WHERE user_id = @u", ("u", derya.Id))).ShouldBe(1);
        (await client.WorksAsync(link)).ShouldBeTrue();
    }

    [Fact]
    public async Task TwoUsesOfOneLink_OneWins()
    {
        using var client = factory.CreateApiClient();
        var (derya, link, _) = await LinkedUserAsync(client);

        var answers = await factory.UserInTurnAsync(derya.Id,
            () => client.CompleteResetAsync(link.Token, "birinci-parola-1"), () => client.CompleteResetAsync(link.Token, "ikinci-parola-22"));

        answers.Select(answer => answer.StatusCode).ShouldBe([HttpStatusCode.NoContent, HttpStatusCode.NotFound]);
        (await client.LoginAsync(derya.Email, "birinci-parola-1")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.LoginAsync(derya.Email, "ikinci-parola-22")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    /// <summary>AC-4: the old password was right when it was checked; no session of it is left open.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SignInWithTheOldPassword_LeavesNoOpenSession(bool signInFirst)
    {
        using var client = factory.CreateApiClient();
        var (derya, link, _) = await LinkedUserAsync(client);
        Func<Task<HttpResponseMessage>> signIn = () => client.LoginAsync(derya.Email, ApiFactory.SeedPassword);
        Func<Task<HttpResponseMessage>> complete = () => client.CompleteResetAsync(link.Token);

        var answers = await factory.UserInTurnAsync(derya.Id, signInFirst ? [signIn, complete] : [complete, signIn]);

        var (signedIn, completed) = signInFirst ? (answers[0], answers[1]) : (answers[1], answers[0]);
        completed.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        signedIn.StatusCode.ShouldBe(signInFirst ? HttpStatusCode.OK : HttpStatusCode.Unauthorized);
        if (signInFirst)
        {
            await ShouldBeClosedAsync(client, signedIn);
        }

        (await OpenSessionsAsync(derya.Id)).ShouldBe(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Refresh_LeavesNoOpenSession(bool refreshFirst)
    {
        using var client = factory.CreateApiClient();
        var (derya, link, _) = await LinkedUserAsync(client);
        var (token, refresh, _) = await client.SignInAsync(derya.Email);
        var session = await factory.ScalarAsync<Guid>("SELECT id FROM sessions WHERE user_id = @u", ("u", derya.Id));
        Func<Task<HttpResponseMessage>> renew = () => client.RefreshAsync(refresh);
        Func<Task<HttpResponseMessage>> complete = () => client.CompleteResetAsync(link.Token);

        var answers = await factory.InTurnAsync("sessions", "id", session, null, refreshFirst ? [renew, complete] : [complete, renew]);

        var (refreshed, completed) = refreshFirst ? (answers[0], answers[1]) : (answers[1], answers[0]);
        completed.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        refreshed.StatusCode.ShouldBe(refreshFirst ? HttpStatusCode.OK : HttpStatusCode.Unauthorized);
        if (refreshFirst)
        {
            await ShouldBeClosedAsync(client, refreshed);
        }

        (await client.GetScorecardAsync(token)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await OpenSessionsAsync(derya.Id)).ShouldBe(0);
    }

    /// <summary>
    /// AC-5 and AC-6: a link that ended meanwhile sets no password; whichever came first, the open session ends. Only
    /// another link, made first, leaves it open.
    /// </summary>
    [Theory]
    [InlineData("disable", true)]
    [InlineData("disable", false)]
    [InlineData("role", true)]
    [InlineData("role", false)]
    [InlineData("replace", true)]
    [InlineData("replace", false)]
    public async Task UsingBesideAChange_ACancelledLinkSetsNothing(string what, bool completeFirst)
    {
        using var client = factory.CreateApiClient();
        var (derya, link, owner) = await LinkedUserAsync(client);
        var pending = (await client.UserAsync(owner, derya.Id)).PasswordReset!.Id;
        await client.TokenAsync(derya.Email);
        (await OpenSessionsAsync(derya.Id)).ShouldBe(1);
        Func<Task<HttpResponseMessage>> complete = () => client.CompleteResetAsync(link.Token);
        Func<Task<HttpResponseMessage>> change = what switch
        {
            "disable" => () => client.DisableAsync(owner, derya.Id, 0),
            "role" => () => client.ChangeRoleAsync(owner, derya.Id, "finans", 0),
            _ => () => client.ResetLinkAsync(owner, derya.Id, 0, pending),
        };
        var oldHash = await HashAsync(derya.Id);

        var answers = await factory.UserInTurnAsync(derya.Id, completeFirst ? [complete, change] : [change, complete]);

        var (completed, changed) = completeFirst ? (answers[0], answers[1]) : (answers[1], answers[0]);
        completed.StatusCode.ShouldBe(completeFirst ? HttpStatusCode.NoContent : HttpStatusCode.NotFound);
        changed.StatusCode.ShouldBe(completeFirst ? HttpStatusCode.Conflict : HttpStatusCode.OK); // the new password raised the version
        ((await HashAsync(derya.Id)) == oldHash).ShouldBe(!completeFirst);
        (await client.WorksAsync(link)).ShouldBeFalse();
        (await OpenSessionsAsync(derya.Id)).ShouldBe(what == "replace" && !completeFirst ? 1 : 0);
    }

    /// <summary>AC-6: whoever stops being an owner leaves no link behind, also not one made at the same moment.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MakingBesideLosingOwnership_LeavesNoLink(bool makeFirst)
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var ece = await factory.NewUserAsync(Role.Sahip, "Ece Su");
        var eceToken = await client.TokenAsync(ece.Email);
        var derya = await factory.NewUserAsync();
        Func<Task<HttpResponseMessage>> make = () => client.ResetLinkAsync(eceToken, derya.Id);
        Func<Task<HttpResponseMessage>> drop = () => client.ChangeRoleAsync(owner, ece.Id, "satis", 0);

        var answers = await factory.UserInTurnAsync(ece.Id, makeFirst ? [make, drop] : [drop, make]);

        answers.Select(answer => answer.StatusCode).ShouldBe([HttpStatusCode.OK, makeFirst ? HttpStatusCode.OK : HttpStatusCode.Unauthorized]);
        (await factory.ScalarAsync<long>("SELECT count(*) FROM password_resets")).ShouldBe(0);
    }

    /// <summary>AC-6: a link made beside the person's own change is either cancelled by it or refused as made from an old screen.</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task MakingBesideThePersonsChange_LeavesNoLink(bool disable, bool makeFirst)
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var ece = await client.TokenAsync((await factory.NewUserAsync(Role.Sahip, "Ece Su")).Email);
        var derya = await factory.NewUserAsync();
        Func<Task<HttpResponseMessage>> make = () => client.ResetLinkAsync(ece, derya.Id);
        Func<Task<HttpResponseMessage>> change = () => disable ? client.DisableAsync(owner, derya.Id, 0) : client.ChangeRoleAsync(owner, derya.Id, "finans", 0);

        var answers = await factory.UserInTurnAsync(derya.Id, makeFirst ? [make, change] : [change, make]);

        answers.Select(answer => answer.StatusCode).ShouldBe([HttpStatusCode.OK, makeFirst ? HttpStatusCode.OK : HttpStatusCode.Conflict]);
        (await factory.ScalarAsync<long>("SELECT count(*) FROM password_resets")).ShouldBe(0);
    }

    private async Task<(UsersApi.Detail User, PasswordResetsApi.Ready Link, string Owner)> LinkedUserAsync(HttpClient client)
    {
        var owner = await client.TokenAsync("sahip@boreas.test");
        var derya = await factory.NewUserAsync();
        return (derya, await client.LinkedAsync(owner, derya.Id), owner);
    }

    private static async Task ShouldBeClosedAsync(HttpClient client, HttpResponseMessage signedIn)
    {
        (await client.GetScorecardAsync((await signedIn.SignedInAsync()).AccessToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.RefreshAsync(signedIn.RefreshToken())).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private Task<string> HashAsync(Guid userId) => factory.ScalarAsync<string>("SELECT password_hash FROM users WHERE id = @u", ("u", userId));

    private Task<long> OpenSessionsAsync(Guid userId) =>
        factory.ScalarAsync<long>("SELECT count(*) FROM sessions WHERE user_id = @u AND revoked_at IS NULL", ("u", userId));
}
