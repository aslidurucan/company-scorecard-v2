using System.Net;
using Scorecard.Domain.Identity;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0011, AC-9: every event of Req 6 once, with ids only; without its event nothing happens; no secret is kept.</summary>
[Trait("Category", "Integration")]
public class PasswordResetEventLogTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task EveryEvent_IsWrittenOnce_WithIdsOnly()
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var ownerId = await factory.UserIdAsync("sahip@boreas.test");
        var boreas = await factory.ScalarAsync<Guid>("SELECT organization_id FROM users WHERE id = @id", ("id", ownerId));
        var first = await factory.NewUserAsync(name: "Saklı Kişi");
        var second = await factory.NewUserAsync(name: "Saklı Kişi");
        var ece = await factory.NewUserAsync(Role.Sahip, "Saklı Kişi");
        var eceToken = await client.TokenAsync(ece.Email);

        await client.LinkedAsync(owner, first.Id);
        var used = await client.LinkedAsync(owner, first.Id); // replacing writes no cancellation
        (await client.CompleteResetAsync(used.Token).StatusAsync()).ShouldBe(HttpStatusCode.NoContent);
        await client.LinkedAsync(owner, first.Id);
        (await client.ChangeRoleAsync(owner, first.Id, "finans", 1).StatusAsync()).ShouldBe(HttpStatusCode.OK);
        await client.LinkedAsync(eceToken, second.Id);
        (await client.DisableAsync(owner, ece.Id, 0).StatusAsync()).ShouldBe(HttpStatusCode.OK);

        (await EventsAsync(first.Id)).ShouldBe(
        [
            Line("PasswordResetLinkCreated", ownerId, first.Id, "user"),
            Line("PasswordResetLinkCreated", ownerId, first.Id, "user"),
            Line("PasswordResetCompleted", null, first.Id, "self"),
            Line("PasswordResetLinkCreated", ownerId, first.Id, "user"),
            Line("PasswordResetLinkCancelled", ownerId, first.Id, "user"),
        ]);
        (await EventsAsync(second.Id)).ShouldBe(
        [
            Line("PasswordResetLinkCreated", ece.Id, second.Id, "user"), Line("PasswordResetLinkCancelled", ownerId, second.Id, "user"),
        ]);
        var log = await factory.ScalarAsync<string>("SELECT string_agg(row_to_json(e)::text, ' ') FROM event_log e");
        foreach (var secret in new[] { "sakl", "@", first.Email.Split('@')[0], used.Token, PasswordResetsApi.NewPassword })
        {
            log.ShouldNotContain(secret, Case.Insensitive);
        }

        string Line(string type, Guid? by, Guid user, string actor) =>
            $"{type}|{ApiFactory.Now:yyyy-MM-dd HH:mm}|{boreas}|{by?.ToString() ?? "-"}|user={user} actor={actor}";
    }

    /// <summary>Expiring is no event, also when a change removes the expired row.</summary>
    [Fact]
    public async Task ExpiredLink_EndsWithoutAnEvent()
    {
        using var client = factory.CreateApiClient();
        var derya = await factory.NewUserAsync();
        await client.LinkedAsync(await client.TokenAsync("sahip@boreas.test"), derya.Id);
        factory.Clock.Advance(TimeSpan.FromHours(24));

        (await client.DisableAsync(await client.TokenAsync("sahip@boreas.test"), derya.Id, 0).StatusAsync()).ShouldBe(HttpStatusCode.OK);

        (await EventsAsync(derya.Id)).ShouldHaveSingleItem().ShouldStartWith("PasswordResetLinkCreated");
        (await factory.ScalarAsync<long>("SELECT count(*) FROM password_resets")).ShouldBe(0);
    }

    [Fact]
    public async Task EventCannotBeWritten_NothingChanges()
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var derya = await factory.NewUserAsync();
        var (token, _, _) = await client.SignInAsync(derya.Email);
        var link = await client.LinkedAsync(owner, derya.Id);
        var pending = (await client.UserAsync(owner, derya.Id)).PasswordReset!.Id;
        var before = await factory.AccessSnapshotAsync();
        await factory.ExecuteAsync("""
            CREATE FUNCTION test_no_event() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'no event'; END $$;
            CREATE TRIGGER test_no_event BEFORE INSERT ON event_log FOR EACH ROW WHEN (NEW.type LIKE 'PasswordReset%') EXECUTE FUNCTION test_no_event();
            """);
        try
        {
            (await client.ResetLinkAsync(owner, derya.Id, 0, pending).StatusAsync()).ShouldBe(HttpStatusCode.ServiceUnavailable);
            (await client.CompleteResetAsync(link.Token).StatusAsync()).ShouldBe(HttpStatusCode.ServiceUnavailable);
            (await client.ChangeRoleAsync(owner, derya.Id, "finans", 0).StatusAsync()).ShouldBe(HttpStatusCode.ServiceUnavailable);
            (await client.DisableAsync(owner, derya.Id, 0).StatusAsync()).ShouldBe(HttpStatusCode.ServiceUnavailable);
        }
        finally
        {
            await factory.ExecuteAsync("DROP TRIGGER test_no_event ON event_log; DROP FUNCTION test_no_event();");
        }

        (await factory.AccessSnapshotAsync()).ShouldBe(before);
        (await client.GetScorecardAsync(token)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.WorksAsync(link)).ShouldBeTrue();
    }

    [Fact]
    public async Task LinkAndPassword_NotInDatabaseOrLogs()
    {
        const string password = "Secilen-Gizli-Parola-2";
        using var client = factory.CreateApiClient("203.0.113.73");
        var owner = await client.TokenAsync("sahip@boreas.test");
        var derya = await factory.NewUserAsync();
        var used = await client.LinkedAsync(owner, derya.Id);
        (await client.PreviewResetAsync(used.Token)).Dispose();
        (await client.CompleteResetAsync(used.Token, "kisa-gizli")).Dispose();
        (await client.CompleteResetAsync(used.Token, password).StatusAsync()).ShouldBe(HttpStatusCode.NoContent);
        var pending = await client.LinkedAsync(owner, derya.Id);

        var database = await factory.ScalarAsync<string>(
            "SELECT concat((SELECT string_agg(u::text, ' ') FROM users u), (SELECT string_agg(r::text, ' ') FROM password_resets r), (SELECT string_agg(e::text, ' ') FROM event_log e))");
        var logs = factory.Logs.All;

        foreach (var secret in new[] { used.Token, pending.Token, password, "kisa-gizli" })
        {
            database.ShouldNotContain(secret);
            logs.ShouldNotContain(secret);
        }

        logs.ShouldNotContain(derya.Email);
        (await factory.ScalarAsync<int>("SELECT length(token_hash) FROM password_resets WHERE user_id = @u", ("u", derya.Id))).ShouldBe(64); // the hash is there
    }

    private async Task<string[]> EventsAsync(Guid userId) => (await factory.ScalarAsync<string>(
        "SELECT string_agg(concat_ws('|', type, to_char(occurred_at AT TIME ZONE 'UTC', 'YYYY-MM-DD HH24:MI'), organization_id, coalesce(user_id::text, '-'), detail), E'\\n' ORDER BY id) "
        + "FROM event_log WHERE type LIKE 'PasswordReset%' AND detail LIKE @u", ("u", $"user={userId} %"))).Split('\n');
}
