using System.Net;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0008, AC-4: ten tries a minute from one IP, previewing and accepting together, apart from sign-in.</summary>
[Trait("Category", "Integration")]
public class InvitationLimitTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task EleventhTry_IsRefused_EvenWithAGoodLink_AndAMinuteLaterWorks()
    {
        const string ip = "198.51.100.90";
        using var owner = factory.CreateApiClient();
        var ready = await owner.InvitedAsync(await owner.TokenAsync("sahip@boreas.test"), "sinir@boreas.test");
        using var visitor = factory.CreateApiClient(ip);
        for (var i = 0; i < 10; i++)
        {
            var sending = i % 2 == 0 ? visitor.PreviewAsync($"tahmin-{i}") : visitor.AcceptAsync($"tahmin-{i}");
            (await sending.StatusAsync()).ShouldBe(HttpStatusCode.NotFound);
        }

        foreach (var eleventh in new[] { await visitor.PreviewAsync(ready.Token), await visitor.AcceptAsync(ready.Token) })
        {
            eleventh.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
            eleventh.Headers.RetryAfter?.Delta.ShouldBe(TimeSpan.FromSeconds(60));
            var problem = await eleventh.ProblemAsync();
            problem.Type.ShouldBe("urn:scorecard:invitations:rate-limited");
            problem.Title.ShouldBe("Çok fazla deneme. Lütfen bir dakika sonra tekrar deneyin.");
        }

        (await factory.ScalarAsync<long>("SELECT count(*) FROM event_log WHERE type = 'IpRateLimited' AND ip = @ip AND detail = 'invitation'", ("ip", ip))).ShouldBe(1);
        (await visitor.LoginAsync("satis@boreas.test", ApiFactory.SeedPassword).StatusAsync()).ShouldBe(HttpStatusCode.OK); // sign-in counts apart
        (await owner.PreviewAsync(ready.Token).StatusAsync()).ShouldBe(HttpStatusCode.OK); // another IP

        factory.Clock.Advance(TimeSpan.FromMinutes(1) + TimeSpan.FromMilliseconds(1));
        (await visitor.AcceptAsync(ready.Token).StatusAsync()).ShouldBe(HttpStatusCode.NoContent);
    }
}
