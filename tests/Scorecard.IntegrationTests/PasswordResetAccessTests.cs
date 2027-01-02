using System.Net;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0011, AC-5 and AC-8: what an outsider learns from a link, the limit on trying, and the organization's boundary.</summary>
[Trait("Category", "Integration")]
public class PasswordResetAccessTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private static readonly TimeSpan Instant = TimeSpan.FromMilliseconds(1);

    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task EveryInvalidLink_GetsTheSameBytes()
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var expired = await client.LinkedAsync(owner, (await factory.NewUserAsync()).Id);
        factory.Clock.Advance(TimeSpan.FromHours(24));
        owner = await client.TokenAsync("sahip@boreas.test");
        var used = await client.LinkedAsync(owner, (await factory.NewUserAsync()).Id);
        (await client.CompleteResetAsync(used.Token).StatusAsync()).ShouldBe(HttpStatusCode.NoContent);
        var twice = await factory.NewUserAsync();
        var replaced = await client.LinkedAsync(owner, twice.Id);
        var present = await client.LinkedAsync(owner, twice.Id);
        var dropped = await factory.NewUserAsync();
        var cancelled = await client.LinkedAsync(owner, dropped.Id);
        (await client.DisableAsync(owner, dropped.Id, 0).StatusAsync()).ShouldBe(HttpStatusCode.OK);

        var number = 0;
        foreach (var send in new Func<HttpClient, string?, Task<HttpResponseMessage>>[]
                 {
                     (visitor, link) => visitor.PreviewResetAsync(link),
                     (visitor, link) => visitor.CompleteResetAsync(link),
                     (visitor, link) => visitor.CompleteResetAsync(link, "kisa"), // the link is told before the password
                 })
        {
            using var visitor = factory.CreateApiClient($"198.51.100.{50 + number++}");
            var never = await send(visitor, "hic-var-olmamis").SnapshotAsync();
            never.Status.ShouldBe(HttpStatusCode.NotFound);
            never.Body.ShouldContain(PasswordResetsApi.InvalidType);
            foreach (var link in new[] { expired.Token, used.Token, replaced.Token, cancelled.Token, "", null })
            {
                (await send(visitor, link).SnapshotAsync()).ShouldBe(never);
            }
        }

        using var last = factory.CreateApiClient("198.51.100.60");
        (await last.WorksAsync(present)).ShouldBeTrue();
    }

    [Fact]
    public async Task Link_WorksUntilTheInstantBeforeTwentyFourHours()
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var inTime = await client.LinkedAsync(owner, (await factory.NewUserAsync()).Id);
        var late = await client.LinkedAsync(owner, (await factory.NewUserAsync()).Id);

        factory.Clock.Advance(TimeSpan.FromHours(24) - Instant);
        (await client.CompleteResetAsync(inTime.Token).StatusAsync()).ShouldBe(HttpStatusCode.NoContent);
        (await client.WorksAsync(late)).ShouldBeTrue();

        factory.Clock.Advance(Instant);
        (await client.CompleteResetAsync(late.Token).StatusAsync()).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task EleventhTry_IsRefused_ApartFromInvitationsAndSignIn()
    {
        const string ip = "198.51.100.91";
        using var owner = factory.CreateApiClient();
        var token = await owner.TokenAsync("sahip@boreas.test");
        var link = await owner.LinkedAsync(token, (await factory.NewUserAsync()).Id);
        var invitation = await owner.InvitedAsync(token, "ayri.sayac@boreas.test");
        using var visitor = factory.CreateApiClient(ip);
        for (var i = 0; i < 10; i++)
        {
            var sending = i % 2 == 0 ? visitor.PreviewResetAsync($"tahmin-{i}") : visitor.CompleteResetAsync($"tahmin-{i}");
            (await sending.StatusAsync()).ShouldBe(HttpStatusCode.NotFound);
        }

        foreach (var eleventh in new[] { await visitor.PreviewResetAsync(link.Token), await visitor.CompleteResetAsync(link.Token) })
        {
            eleventh.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
            eleventh.Headers.RetryAfter?.Delta.ShouldBe(TimeSpan.FromSeconds(60));
            var problem = await eleventh.ProblemAsync();
            problem.Type.ShouldBe("urn:scorecard:password-resets:rate-limited");
            problem.Title.ShouldBe("Çok fazla deneme. Lütfen bir dakika sonra tekrar deneyin.");
        }

        (await factory.ScalarAsync<long>("SELECT count(*) FROM event_log WHERE type = 'IpRateLimited' AND ip = @ip AND detail = 'password-reset'", ("ip", ip))).ShouldBe(1);
        (await visitor.PreviewAsync(invitation.Token).StatusAsync()).ShouldBe(HttpStatusCode.OK);
        (await visitor.LoginAsync("satis@boreas.test", ApiFactory.SeedPassword).StatusAsync()).ShouldBe(HttpStatusCode.OK);

        factory.Clock.Advance(TimeSpan.FromMinutes(1) + Instant);
        (await visitor.CompleteResetAsync(link.Token).StatusAsync()).ShouldBe(HttpStatusCode.NoContent);
    }

    /// <summary>AC-7 through the API: the limits' codes, and the link is not used up.</summary>
    [Fact]
    public async Task RefusedPassword_KeepsTheLink()
    {
        using var client = factory.CreateApiClient();
        var link = await client.LinkedAsync(await client.TokenAsync("sahip@boreas.test"), (await factory.NewUserAsync()).Id);

        foreach (var (length, reason) in new[] { (0, "required"), (11, "too-short"), (129, "too-long") })
        {
            (await client.CompleteResetAsync(link.Token, new string('p', length)).ReadAsync<QuotesApi.Refused>(HttpStatusCode.BadRequest))
                .Errors!["password"].ShouldBe(reason);
        }

        (await client.CompleteResetAsync(link.Token, new string('p', 128)).StatusAsync()).ShouldBe(HttpStatusCode.NoContent);
    }

    /// <summary>AC-8: another organization's user is no different from one that does not exist, and nothing of theirs changes.</summary>
    [Fact]
    public async Task OtherOrganizationsUser_SameAnswerAsNone_AndNothingChanges()
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var kuzey = await client.TokenAsync("sahip@kuzey.test");
        var (token, refresh, _) = await client.SignInAsync("satis@kuzey.test");
        var foreign = await factory.UserIdAsync("satis@kuzey.test");
        var link = await client.LinkedAsync(kuzey, foreign);
        var pending = (await client.UserAsync(kuzey, foreign)).PasswordReset!.Id;
        var before = await factory.AccessSnapshotAsync();

        foreach (var (version, seen) in new (int?, Guid?)[] { (0, pending), (0, null), (9, null) })
        {
            var none = await client.ResetLinkAsync(owner, Guid.NewGuid(), version, seen).AnswerAsync();
            none.ShouldStartWith("404");
            (await client.ResetLinkAsync(owner, foreign, version, seen).AnswerAsync()).ShouldBe(none);
            (await client.ResetLinkAsync(owner, "bozuk-kimlik", version, seen).AnswerAsync()).ShouldBe(none);
        }

        (await factory.AccessSnapshotAsync()).ShouldBe(before);
        (await client.GetScorecardAsync(token)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.RefreshAsync(refresh)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.WorksAsync(link)).ShouldBeTrue();
    }
}
