using System.Net;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0008, AC-3: of operations on one invitation or one e-mail at the same time, only one wins.</summary>
[Trait("Category", "Integration")]
public class InvitationConcurrencyTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task TwoAccepts_OneAccount_TheOtherSeesAnInvalidLink()
    {
        using var client = factory.CreateApiClient();
        var ready = await client.InvitedAsync(await client.TokenAsync("sahip@boreas.test"), "iki.kabul@boreas.test");

        var statuses = await RaceAsync(
            () => client.AcceptAsync(ready.Token, "birinci-parola"),
            () => client.AcceptAsync(ready.Token, "ikinci-parola-1"));

        statuses.Order().ShouldBe([204, 404]);
        (await UsersAsync("iki.kabul@boreas.test")).ShouldBe(1);
        var winner = statuses[0] == 204 ? "birinci-parola" : "ikinci-parola-1";
        (await client.LoginAsync("iki.kabul@boreas.test", winner).StatusAsync()).ShouldBe(HttpStatusCode.OK);
        (await EventsAsync("InvitationAccepted", ready.Id)).ShouldBe(1);
    }

    [Fact]
    public async Task AcceptAndCancel_EitherAnAccountOrACancellation()
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var ready = await client.InvitedAsync(owner, "kabul.iptal@boreas.test");

        var statuses = await RaceAsync(() => client.AcceptAsync(ready.Token), () => client.CancelAsync(owner, ready.Id));

        var accepted = statuses[0] == 204;
        statuses.ShouldBe(accepted ? [204, 409] : [404, 204]);
        (await UsersAsync("kabul.iptal@boreas.test")).ShouldBe(accepted ? 1 : 0);
        (await EventsAsync("InvitationAccepted", ready.Id)).ShouldBe(accepted ? 1 : 0);
        (await EventsAsync("InvitationCancelled", ready.Id)).ShouldBe(accepted ? 0 : 1);
        (await InvitationsAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task AcceptAndRenew_EitherAnAccountOrANewLink()
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var ready = await client.InvitedAsync(owner, "kabul.yenile@boreas.test");

        var statuses = await RaceAsync(() => client.AcceptAsync(ready.Token), () => client.RenewAsync(owner, ready.Id));

        var accepted = statuses[0] == 204;
        statuses.ShouldBe(accepted ? [204, 409] : [404, 200]);
        (await UsersAsync("kabul.yenile@boreas.test")).ShouldBe(accepted ? 1 : 0);
        (await InvitationsAsync()).ShouldBe(accepted ? 0 : 1);
    }

    [Fact]
    public async Task TwoRenewals_OnlyTheWinnersLinkWorks()
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var ready = await client.InvitedAsync(owner, "iki.yenile@boreas.test");

        var responses = await factory.InvitationRaceAsync(() => client.RenewAsync(owner, ready.Id), () => client.RenewAsync(owner, ready.Id));

        responses.Select(response => (int)response.StatusCode).Order().ShouldBe([200, 409]);
        (await responses.Single(response => response.StatusCode == HttpStatusCode.Conflict).ProblemAsync()).Type.ShouldBe("urn:scorecard:invitations:stale");
        var winner = await Task.FromResult(responses.Single(response => response.StatusCode == HttpStatusCode.OK)).ReadAsync<InvitationsApi.Ready>();
        (await client.AcceptAsync(winner.Token).StatusAsync()).ShouldBe(HttpStatusCode.NoContent);
    }

    /// <summary>Two organizations invited one e-mail: the first accept counts, the other is refused and recorded (plan, Risks 12: ux_users_email).</summary>
    [Fact]
    public async Task TwoOrganizationsSameEmail_OneAccount_OneRefusal()
    {
        using var client = factory.CreateApiClient();
        var boreas = await client.InvitedAsync(await client.TokenAsync("sahip@boreas.test"), "ortak@ornek.test");
        var kuzey = await client.InvitedAsync(await client.TokenAsync("sahip@kuzey.test"), "ortak@ornek.test");

        var statuses = await RaceAsync(() => client.AcceptAsync(boreas.Token), () => client.AcceptAsync(kuzey.Token));

        statuses.Order().ShouldBe([204, 409]);
        var (winner, loser) = statuses[0] == 204 ? (boreas, kuzey) : (kuzey, boreas);
        (await UsersAsync("ortak@ornek.test")).ShouldBe(1);
        (await EventsAsync("InvitationAccepted", winner.Id)).ShouldBe(1);
        (await EventsAsync("InvitationEmailRefused", loser.Id)).ShouldBe(1);
        (await EventsAsync("InvitationAccepted", loser.Id)).ShouldBe(0);
    }

    [Fact]
    public async Task TwoInvitesSameEmail_OneInvitation()
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");

        var responses = await factory.InvitationRaceAsync(
            () => client.InviteAsync(owner, "cift@boreas.test"),
            () => client.InviteAsync(owner, "CIFT@boreas.test"));

        responses.Select(response => (int)response.StatusCode).Order().ShouldBe([201, 400]);
        (await Task.FromResult(responses.Single(response => response.StatusCode == HttpStatusCode.BadRequest)).ReadAsync<QuotesApi.Refused>(HttpStatusCode.BadRequest))
            .Errors.ShouldBe(new Dictionary<string, string> { ["email"] = "already-invited" });
        (await InvitationsAsync()).ShouldBe(1);
    }

    private async Task<int[]> RaceAsync(params Func<Task<HttpResponseMessage>>[] requests) =>
        [.. (await factory.InvitationRaceAsync(requests)).Select(response => (int)response.StatusCode)];

    private Task<long> UsersAsync(string email) => factory.ScalarAsync<long>("SELECT count(*) FROM users WHERE email = @e", ("e", email));

    private Task<long> InvitationsAsync() => factory.ScalarAsync<long>("SELECT count(*) FROM invitations");

    private Task<long> EventsAsync(string type, Guid invitationId) => factory.ScalarAsync<long>(
        "SELECT count(*) FROM event_log WHERE type = @t AND detail LIKE @d", ("t", type), ("d", $"invitation={invitationId} %"));
}
