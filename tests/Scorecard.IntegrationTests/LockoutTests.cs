using System.Net;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0002, AC-3: through the real Redis counters, each boundary one instant (1 ms) before and after.</summary>
[Trait("Category", "Integration")]
public class LockoutTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private static readonly TimeSpan Instant = TimeSpan.FromMilliseconds(1);

    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Lockout_FifthFailureInWindow_Locks()
    {
        using var client = factory.CreateApiClient();

        await FailAsync(client, "satis@boreas.test", 4);
        using var fifth = await client.LoginAsync("satis@boreas.test", "wrong-password-1234");
        using var correct = await client.LoginAsync("satis@boreas.test", ApiFactory.SeedPassword);

        fifth.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        var problem = await fifth.ProblemAsync();
        problem.Type.ShouldBe("urn:scorecard:auth:locked");
        problem.Title.ShouldBe("Çok fazla hatalı deneme. Lütfen 15 dakika sonra tekrar deneyin.");
        correct.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        (await correct.ProblemAsync()).Type.ShouldBe("urn:scorecard:auth:locked");
    }

    [Fact]
    public async Task Locked_CorrectPasswordRejected_AcceptedAfter15Min()
    {
        using var client = factory.CreateApiClient();
        await FailAsync(client, "finans@boreas.test", 4);
        (await client.LoginAsync("finans@boreas.test", "wrong-password-1234")).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);

        factory.Clock.Advance(TimeSpan.FromMinutes(15) - Instant);
        using var justBefore = await client.LoginAsync("finans@boreas.test", ApiFactory.SeedPassword);
        factory.Clock.Advance(Instant * 2);
        using var justAfter = await client.LoginAsync("finans@boreas.test", ApiFactory.SeedPassword);

        justBefore.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        justAfter.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Lockout_UnknownEmail_SameLock()
    {
        using var known = factory.CreateApiClient("203.0.113.21");
        using var unknown = factory.CreateApiClient("203.0.113.22");

        await FailAsync(known, "goruntuleyici@boreas.test", 4);
        await FailAsync(unknown, "nobody@boreas.test", 4);
        using var knownFifth = await known.LoginAsync("goruntuleyici@boreas.test", "wrong-password-1234");
        using var unknownFifth = await unknown.LoginAsync("nobody@boreas.test", "wrong-password-1234");

        unknownFifth.StatusCode.ShouldBe(knownFifth.StatusCode);
        unknownFifth.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        (await unknownFifth.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))
            .ShouldBe(await knownFifth.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SuccessfulLogin_ResetsFailureCount()
    {
        using var client = factory.CreateApiClient();

        await FailAsync(client, "sahip@kuzey.test", 4);
        (await client.LoginAsync("sahip@kuzey.test", ApiFactory.SeedPassword)).StatusCode.ShouldBe(HttpStatusCode.OK);
        factory.Clock.Advance(TimeSpan.FromMinutes(1) + Instant); // a new IP minute; the 15-minute window still holds all

        await FailAsync(client, "sahip@kuzey.test", 4);
        using var afterReset = await client.LoginAsync("sahip@kuzey.test", ApiFactory.SeedPassword);

        afterReset.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task FailuresOutsideWindow_NotCounted()
    {
        using var first = factory.CreateApiClient("203.0.113.31");
        using var second = factory.CreateApiClient("203.0.113.32");
        await FailAsync(first, "satis@kuzey.test", 4);
        await FailAsync(second, "finans@kuzey.test", 4);

        factory.Clock.Advance(TimeSpan.FromMinutes(15) - Instant);
        using var inside = await first.LoginAsync("satis@kuzey.test", "wrong-password-1234");
        factory.Clock.Advance(Instant * 2);
        using var outside = await second.LoginAsync("finans@kuzey.test", "wrong-password-1234");

        inside.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests); // 5 failures inside 15 minutes
        outside.StatusCode.ShouldBe(HttpStatusCode.Unauthorized); // the 4 old ones fell out of the window
    }

    /// <summary>
    /// Review round 1, M-1: concurrent attempts from several IPs (each under its IP limit) must not verify more
    /// than 5 passwords for one e-mail in the window — the attempt is counted before the password is checked.
    /// </summary>
    [Fact]
    public async Task ConcurrentAttempts_VerifyAtMostFivePasswords()
    {
        var clients = new[] { "203.0.113.31", "203.0.113.32", "203.0.113.33" }.Select(ip => factory.CreateApiClient(ip)).ToList();
        var before = factory.PasswordVerifier.Calls;

        var responses = await Task.WhenAll(
            clients.SelectMany(client => Enumerable.Range(0, 10).Select(_ => client.LoginAsync("sahip@kuzey.test", "wrong-password-1234"))));

        (factory.PasswordVerifier.Calls - before).ShouldBeLessThanOrEqualTo(5);
        responses.Count(r => r.StatusCode == HttpStatusCode.Unauthorized).ShouldBeLessThanOrEqualTo(4);
        responses.Where(r => r.StatusCode != HttpStatusCode.Unauthorized)
            .ShouldAllBe(r => r.StatusCode == HttpStatusCode.TooManyRequests);
        foreach (var locked in responses.Where(r => r.StatusCode == HttpStatusCode.TooManyRequests))
        {
            (await locked.ProblemAsync()).Type.ShouldBe("urn:scorecard:auth:locked");
        }

        using var correct = await clients[0].LoginAsync("sahip@kuzey.test", ApiFactory.SeedPassword);
        correct.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests); // the e-mail is locked afterwards

        foreach (var response in responses)
        {
            response.Dispose();
        }

        clients.ForEach(client => client.Dispose());
    }

    private static async Task FailAsync(HttpClient client, string email, int times)
    {
        for (var i = 0; i < times; i++)
        {
            using var response = await client.LoginAsync(email, "wrong-password-1234");
            response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }
    }
}
