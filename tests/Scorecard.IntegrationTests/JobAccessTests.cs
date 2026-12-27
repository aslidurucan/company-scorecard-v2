using System.Net;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0006, AC-10 and AC-11: organization, role and ownership on closing quotes and reading jobs.</summary>
[Trait("Category", "Integration")]
public class JobAccessTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private static readonly string[] Operations = ["win", "preview", "lose", "abandon"];

    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData("sahip@boreas.test", "sahip@kuzey.test")] // another organization's
    [InlineData("satis@boreas.test", "sahip@kuzey.test")]
    [InlineData("satis@boreas.test", "sahip@boreas.test")] // a colleague's, for Satış
    public async Task UnseenQuote_CannotBeClosed_TheSame404AsAMissingOne(string user, string ownerOfQuote)
    {
        using var client = factory.CreateApiClient();
        var (token, owner) = (await client.TokenAsync(user), await client.TokenAsync(ownerOfQuote));
        var sent = await client.SentAsync(owner);
        var won = await client.WonAsync(owner);
        var before = await factory.SnapshotAsync();

        foreach (var operation in Operations)
        {
            var missing = await AnswerAsync(client, token, operation, Guid.NewGuid().ToString(), 1);

            missing.ShouldStartWith("404 ");
            (await AnswerAsync(client, token, operation, sent.Id.ToString(), sent.Version)).ShouldBe(missing, operation);
            (await AnswerAsync(client, token, operation, sent.Id.ToString(), 99)).ShouldBe(missing, operation + ", old version");
            (await AnswerAsync(client, token, operation, won.Id.ToString(), won.Version)).ShouldBe(missing, operation + ", closed");
            (await AnswerAsync(client, token, operation, "bozuk", 1)).ShouldBe(missing, operation + ", malformed id");
        }

        (await factory.SnapshotAsync()).ShouldBe(before);
    }

    [Fact]
    public async Task AnotherOrganizationsJob_IsTheSame404_AndInNoList()
    {
        using var client = factory.CreateApiClient();
        var kuzey = await client.TokenAsync("sahip@kuzey.test");
        var theirs = await client.WonAsync(kuzey);

        foreach (var email in new[] { "sahip@boreas.test", "satis@boreas.test", "finans@boreas.test" })
        {
            var token = await client.TokenAsync(email);
            var missing = await client.GetAsync($"/api/jobs/{Guid.NewGuid()}", token).AnswerAsync();

            missing.ShouldStartWith("404 ");
            (await client.GetAsync($"/api/jobs/{theirs.Job.Id}", token).AnswerAsync()).ShouldBe(missing);
            (await client.GetAsync("/api/jobs/bozuk", token).AnswerAsync()).ShouldBe(missing);
            var jobs = await client.JobsAsync(token);
            (jobs.Count, jobs.Items.Count).ShouldBe((0, 0));
            var closed = await client.ListedAsync(token, "?status=SONUCLANAN");
            (closed.Matching, closed.HasAny, closed.Rate).ShouldBe((0, false, new QuotesApi.Rate(0, 0, null, null)));
        }
    }

    /// <summary>Finans reads but never closes; Görüntüleyici gets nothing (Req 2 and 7).</summary>
    [Fact]
    public async Task Roles_CloseAndReadAsTheSpecSays()
    {
        using var client = factory.CreateApiClient();
        var (sahip, satis) = (await client.TokenAsync("sahip@boreas.test"), await client.TokenAsync("satis@boreas.test"));
        var sent = await client.SentAsync(satis);
        var before = await factory.SnapshotAsync();
        foreach (var email in new[] { "finans@boreas.test", "goruntuleyici@boreas.test" })
        {
            var token = await client.TokenAsync(email);
            foreach (var operation in Operations)
            {
                (await AnswerAsync(client, token, operation, sent.Id.ToString(), sent.Version)).ShouldStartWith("403 ", Case.Sensitive, email + operation);
            }
        }

        (await factory.SnapshotAsync()).ShouldBe(before);
        var won = await client.WinAsync(sahip, sent.Id, sent.Version).ReadAsync<JobsApi.Won>(); // Sahip closes Satış's quote
        var viewer = await client.TokenAsync("goruntuleyici@boreas.test");
        (await client.GetAsync("/api/jobs", viewer).AnswerAsync()).ShouldStartWith("403 ");
        (await client.GetAsync($"/api/jobs/{won.Job.Id}", viewer).AnswerAsync()).ShouldStartWith("403 ");
        var forFinans = await client.DetailAsync(await client.TokenAsync("finans@boreas.test"), won.Id);
        (forFinans.Status, forFinans.Outcomes.Count, forFinans.Job).ShouldBe(("KAZANILDI", 0, won.Job));
    }

    /// <summary>A colleague's job is seen, but neither whose it is nor its quote: that would open spec 0004's rule.</summary>
    [Fact]
    public async Task Satis_SeesAColleaguesJob_WithoutOwnerAndQuote()
    {
        using var client = factory.CreateApiClient();
        var (sahip, satis, finans) = (
            await client.TokenAsync("sahip@boreas.test"), await client.TokenAsync("satis@boreas.test"), await client.TokenAsync("finans@boreas.test"));
        var ofSahip = await client.WonAsync(sahip, new QuotesApi.Form { Title = "Sahibin işi" });
        var ofSatis = await client.WonAsync(satis);

        (await client.JobsAsync(satis)).Items.Select(job => (job.Id, job.Owner)).ShouldBe([(ofSatis.Job.Id, "Derya Akın"), (ofSahip.Job.Id, null)]);
        var hidden = await client.JobAsync(satis, ofSahip.Job.Id);
        (hidden.Title, hidden.ContractAmount, hidden.Lines.Count, hidden.Owner, hidden.Quote).ShouldBe(("Sahibin işi", "395000.00", 1, null, null));
        foreach (var path in new[] { "/api/jobs", $"/api/jobs/{ofSahip.Job.Id}" })
        {
            var text = await client.GetAsync(path, satis).AnswerAsync();
            text.ShouldNotContain("Selim");
            text.ShouldNotContain(ofSahip.Number);
            text.ShouldNotContain(ofSahip.Id.ToString());
        }

        (await client.JobAsync(satis, ofSatis.Job.Id)).Quote!.Number.ShouldBe(ofSatis.Number);
        foreach (var token in new[] { sahip, finans })
        {
            var job = await client.JobAsync(token, ofSahip.Job.Id);
            (job.Owner, job.Quote).ShouldBe(("Selim Boreas", new JobsApi.SourceQuote(ofSahip.Id, ofSahip.Number, 0)));
        }
    }

    [Fact]
    public async Task Refusals_AreRecorded()
    {
        const string ip = "203.0.113.78";
        using var client = factory.CreateApiClient(ip);
        var (sahip, satis, finans, viewer) = (
            await client.TokenAsync("sahip@boreas.test"), await client.TokenAsync("satis@boreas.test"),
            await client.TokenAsync("finans@boreas.test"), await client.TokenAsync("goruntuleyici@boreas.test"));
        var quote = await client.SentAsync(sahip);
        var job = Guid.NewGuid();

        await AnswerAsync(client, satis, "win", quote.Id.ToString(), quote.Version);
        await AnswerAsync(client, finans, "lose", quote.Id.ToString(), quote.Version);
        await client.GetAsync($"/api/jobs/{job}", finans).AnswerAsync();
        await client.GetAsync($"/api/jobs/{job}", viewer).AnswerAsync();

        foreach (var (type, email, permission, id) in new[]
                 {
                     ("RecordNotFound", "satis@boreas.test", "quotes.write", quote.Id), ("AccessDenied", "finans@boreas.test", "quotes.write", quote.Id),
                     ("RecordNotFound", "finans@boreas.test", "jobs.read", job), ("AccessDenied", "goruntuleyici@boreas.test", "jobs.read", job),
                 })
        {
            (await factory.ScalarAsync<long>(
                "SELECT count(*) FROM event_log WHERE ip = @ip AND type = @type AND user_id = @user AND detail LIKE @permission AND detail LIKE @id",
                ("ip", ip), ("type", type), ("user", await factory.UserIdAsync(email)), ("permission", $"%{permission}%"), ("id", $"%{id}%")))
                .ShouldBe(1, email + type);
        }
    }

    /// <summary>The bodies are bad on purpose: a refusal of the record must not show that.</summary>
    private static Task<string> AnswerAsync(HttpClient client, string token, string operation, string id, int version) =>
        client.SendJsonAsync(
            HttpMethod.Post,
            $"/api/quotes/{id}/" + (operation == "preview" ? "win/preview" : operation),
            new { version, distribution = "AYLIK", reason = "PAHALI", note = new string('n', 501) },
            token).AnswerAsync();
}
