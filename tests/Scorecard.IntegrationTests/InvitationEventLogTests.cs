using System.Net;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0008, AC-8: every event of Req 6 once, ids only; without its event nothing happens.</summary>
[Trait("Category", "Integration")]
public class InvitationEventLogTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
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

        var run = await OperatorCommandTests.RunAsync(factory, "open-organization", "--name", "Saklı Kurum", "--owner-name", "Saklı Sahip", "--owner-email", "sakli.sahip@inci.test");
        var first = await factory.ScalarAsync<Guid>("SELECT id FROM invitations WHERE organization_id = @o", ("o", run.OrganizationId));
        var firstRenewed = await OperatorCommandTests.RunAsync(factory, "renew-first-invitation", "--organization", run.OrganizationId.ToString());
        var invited = await client.InvitedAsync(owner, "sakli.kisi@boreas.test", name: "Saklı Kişi");
        var renewed = await client.RenewAsync(owner, invited.Id).ReadAsync<InvitationsApi.Ready>();
        (await client.AcceptAsync(renewed.Token, "sakli-parola-123").StatusAsync()).ShouldBe(HttpStatusCode.NoContent);
        var user = await factory.UserIdAsync("sakli.kisi@boreas.test");
        var cancelled = await client.InvitedAsync(owner, "sakli.iptal@boreas.test");
        (await client.CancelAsync(owner, cancelled.Id).StatusAsync()).ShouldBe(HttpStatusCode.NoContent);
        var refused = await client.InvitedAsync(owner, "satis@kuzey.test");
        (await client.AcceptAsync(refused.Token).StatusAsync()).ShouldBe(HttpStatusCode.Conflict);

        (await EventsAsync(first)).ShouldBe(
        [
            Line("OrganizationOpened", run.OrganizationId, null, $"invitation={first} actor=operator"),
            Line("InvitationCreated", run.OrganizationId, null, $"invitation={first} actor=operator"),
            Line("InvitationRenewed", run.OrganizationId, null, $"invitation={first} actor=operator"),
        ], ignoreOrder: true);
        (await EventsAsync(invited.Id)).ShouldBe(
        [
            Line("InvitationCreated", boreas, ownerId, $"invitation={invited.Id} actor=user"),
            Line("InvitationRenewed", boreas, ownerId, $"invitation={invited.Id} actor=user"),
            Line("InvitationAccepted", boreas, null, $"invitation={invited.Id} actor=invitee user={user}"),
        ]);
        (await EventsAsync(cancelled.Id)).ShouldBe(
        [
            Line("InvitationCreated", boreas, ownerId, $"invitation={cancelled.Id} actor=user"),
            Line("InvitationCancelled", boreas, ownerId, $"invitation={cancelled.Id} actor=user"),
        ]);
        (await EventsAsync(refused.Id)).ShouldBe(
        [
            Line("InvitationCreated", boreas, ownerId, $"invitation={refused.Id} actor=user"),
            Line("InvitationEmailRefused", boreas, null, $"invitation={refused.Id} actor=invitee"),
        ]);

        var log = await factory.ScalarAsync<string>("SELECT string_agg(row_to_json(e)::text, ' ') FROM event_log e");
        foreach (var secret in new[] { "sakl", "@", run.Token, firstRenewed.Token, invited.Token, renewed.Token, cancelled.Token, refused.Token })
        {
            log.ShouldNotContain(secret, Case.Insensitive);
        }
    }

    [Fact]
    public async Task EventCannotBeWritten_NothingChanges()
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var invited = await client.InvitedAsync(owner, "kalan@boreas.test");
        var before = await StateAsync();
        await factory.ExecuteAsync("""
            CREATE FUNCTION test_no_event() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'no event'; END $$;
            CREATE TRIGGER test_no_event BEFORE INSERT ON event_log FOR EACH ROW WHEN (NEW.type LIKE 'Invitation%') EXECUTE FUNCTION test_no_event();
            """);
        try
        {
            foreach (var request in new Func<Task<HttpResponseMessage>>[]
                     {
                         () => client.InviteAsync(owner, "olmayan@boreas.test"),
                         () => client.RenewAsync(owner, invited.Id),
                         () => client.CancelAsync(owner, invited.Id),
                         () => client.AcceptAsync(invited.Token),
                     })
            {
                (await request().StatusAsync()).ShouldBe(HttpStatusCode.ServiceUnavailable);
            }
        }
        finally
        {
            await factory.ExecuteAsync("DROP TRIGGER test_no_event ON event_log; DROP FUNCTION test_no_event();");
        }

        (await StateAsync()).ShouldBe(before);
    }

    private Task<string> StateAsync() => factory.ScalarAsync<string>(
        "SELECT (SELECT string_agg(row_to_json(i)::text, ' ' ORDER BY id) FROM invitations i) || (SELECT string_agg(row_to_json(u)::text, ' ' ORDER BY id) FROM users u)");

    private static string Line(string type, Guid organization, Guid? user, string detail) =>
        $"{type}|{ApiFactory.Now:yyyy-MM-dd HH:mm}|{organization}|{user?.ToString() ?? "-"}|{detail}";

    private async Task<string[]> EventsAsync(Guid invitationId) => (await factory.ScalarAsync<string>(
        "SELECT string_agg(concat_ws('|', type, to_char(occurred_at AT TIME ZONE 'UTC', 'YYYY-MM-DD HH24:MI'), organization_id, coalesce(user_id::text, '-'), detail), E'\\n' ORDER BY id) "
        + "FROM event_log WHERE detail LIKE @d", ("d", $"invitation={invitationId} %"))).Split('\n');
}
