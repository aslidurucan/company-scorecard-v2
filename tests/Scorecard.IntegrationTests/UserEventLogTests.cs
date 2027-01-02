using System.Net;
using Scorecard.Domain.Identity;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0009, AC-8: every event of Req 7 once, ids and role codes only; without its event nothing happens.</summary>
[Trait("Category", "Integration")]
public class UserEventLogTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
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
        var ece = await factory.NewUserAsync(Role.Sahip, "Saklı Kişi");
        var link = await client.InvitedAsync(await client.TokenAsync(ece.Email), "sakli.davet@boreas.test");

        (await client.DisableAsync(owner, ece.Id, 0).StatusAsync()).ShouldBe(HttpStatusCode.OK);
        (await client.EnableAsync(owner, ece.Id, 1).StatusAsync()).ShouldBe(HttpStatusCode.OK);
        (await client.ChangeRoleAsync(owner, ece.Id, "goruntuleyici", 2).StatusAsync()).ShouldBe(HttpStatusCode.OK);

        (await factory.ScalarAsync<string>(
            "SELECT string_agg(concat_ws('|', type, to_char(occurred_at AT TIME ZONE 'UTC', 'YYYY-MM-DD HH24:MI'), organization_id, user_id, detail), E'\\n' ORDER BY id) "
            + "FROM event_log WHERE detail LIKE @u OR (type = 'InvitationCancelled' AND detail LIKE @i)", ("u", $"user={ece.Id}%"), ("i", $"invitation={link.Id}%")))
            .Split('\n').ShouldBe(
            [
                Line("UserDisabled", $"user={ece.Id}"),
                Line("InvitationCancelled", $"invitation={link.Id} actor=user"),
                Line("UserEnabled", $"user={ece.Id}"),
                Line("UserRoleChanged", $"user={ece.Id} from=sahip to=goruntuleyici"),
            ]);
        var log = await factory.ScalarAsync<string>("SELECT string_agg(row_to_json(e)::text, ' ') FROM event_log e");
        foreach (var secret in new[] { "sakl", "@", ece.Email.Split('@')[0], link.Token })
        {
            log.ShouldNotContain(secret, Case.Insensitive);
        }

        string Line(string type, string detail) => $"{type}|{ApiFactory.Now:yyyy-MM-dd HH:mm}|{boreas}|{ownerId}|{detail}";
    }

    [Theory]
    [InlineData("User%")]
    [InlineData("InvitationCancelled")]
    public async Task EventCannotBeWritten_NothingChanges_AndTheSessionStays(string type)
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var ece = await factory.NewUserAsync(Role.Sahip, "Ece Su");
        var eceToken = await client.TokenAsync(ece.Email);
        var link = await client.InvitedAsync(eceToken, "kalan@boreas.test");
        var disabled = await factory.NewUserAsync();
        (await client.DisableAsync(owner, disabled.Id, 0).StatusAsync()).ShouldBe(HttpStatusCode.OK);
        var before = await factory.AccessSnapshotAsync();
        await factory.ExecuteAsync($"""
            CREATE FUNCTION test_no_event() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'no event'; END $$;
            CREATE TRIGGER test_no_event BEFORE INSERT ON event_log FOR EACH ROW WHEN (NEW.type LIKE '{type}') EXECUTE FUNCTION test_no_event();
            """);
        try
        {
            (await client.DisableAsync(owner, ece.Id, 0).StatusAsync()).ShouldBe(HttpStatusCode.ServiceUnavailable);
            (await client.ChangeRoleAsync(owner, ece.Id, "satis", 0).StatusAsync()).ShouldBe(HttpStatusCode.ServiceUnavailable);
            if (type == "User%")
            {
                (await client.EnableAsync(owner, disabled.Id, 1).StatusAsync()).ShouldBe(HttpStatusCode.ServiceUnavailable);
            }
        }
        finally
        {
            await factory.ExecuteAsync("DROP TRIGGER test_no_event ON event_log; DROP FUNCTION test_no_event();");
        }

        (await factory.AccessSnapshotAsync()).ShouldBe(before);
        (await client.GetUsersAsync(eceToken)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.PreviewAsync(link.Token).StatusAsync()).ShouldBe(HttpStatusCode.OK);
    }
}
