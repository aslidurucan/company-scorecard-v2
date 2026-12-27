using System.Net;
using Shouldly;
using Plan = Scorecard.IntegrationTests.JobsApi.Plan;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0006, AC-3, AC-4, AC-6, AC-7 and AC-8 (BR-6, BR-9): winning a quote opens its one job, whole or not at all.</summary>
[Trait("Category", "Integration")]
public class QuoteWinTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task BR6_Win_OpensTheJobFromTheLastRevision()
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var quote = await client.SentAsync(token, new QuotesApi.Form { Amount = "500000", Title = "Depo", CustomerTitle = "Vega" });
        var r1 = await client.ReviseAsync(token, quote.Id, quote.Version, "480000", "indirim").ReadAsync<QuotesApi.Saved>();
        var sent = await client.MarkSentAsync(token, quote.Id, r1.Version).ReadAsync<QuotesApi.Saved>();

        var won = await client.WinAsync(token, quote.Id, sent.Version, Plan.Equal("7")).ReadAsync<JobsApi.Won>();

        won.Job.Number.ShouldBe("İŞ-001");
        var detail = await client.DetailAsync(token, quote.Id);
        (detail.Status, detail.ClosedOn, detail.Job).ShouldBe(("KAZANILDI", new DateOnly(2026, 12, 20), won.Job));
        var job = await client.JobAsync(token, won.Job.Id);
        (job.Number, job.Title, job.Customer, job.Owner, job.ContractAmount, job.Distribution, job.Status, job.OpenedOn, job.Total)
            .ShouldBe(("İŞ-001", "Depo", "Vega", "Derya Akın", "480000.00", "ESIT_TAKSIT", "AKTIF", new DateOnly(2026, 12, 20), "480000.00"));
        job.Quote.ShouldBe(new JobsApi.SourceQuote(quote.Id, quote.Number, 1));
        job.Lines.ShouldBe(
        [
            .. new[] { "2026-12", "2027-01", "2027-02", "2027-03", "2027-04", "2027-05" }.Select(month => new JobsApi.Line(month, "68571.43", "BEKLIYOR")),
            new JobsApi.Line("2027-06", "68571.42", "BEKLIYOR"),
        ]);
        (await factory.ScalarAsync<long>("SELECT count(*) FROM jobs")).ShouldBe(1);
    }

    /// <summary>An expired quote is won with a warning, not refused (Req 1).</summary>
    [Fact]
    public async Task Win_ExpiredQuote_IsAccepted()
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var quote = await client.SentAsync(token, new QuotesApi.Form { ValidUntil = "2026-12-20" });
        factory.Clock.Advance(TimeSpan.FromDays(3));
        token = await client.TokenAsync("satis@boreas.test");
        (await client.DetailAsync(token, quote.Id)).Expired.ShouldBeTrue();

        await client.WinAsync(token, quote.Id, quote.Version).ReadAsync<JobsApi.Won>();

        (await client.DetailAsync(token, quote.Id)).Expired.ShouldBeFalse();
    }

    /// <summary>Each of the five writes fails in turn: nothing of the others stays.</summary>
    [Theory]
    [InlineData("quotes", "BEFORE UPDATE", "true")]
    [InlineData("jobs", "BEFORE INSERT", "true")]
    [InlineData("revenue_lines", "BEFORE INSERT", "EXTRACT(MONTH FROM NEW.period) = 1")] // the second of two lines
    [InlineData("event_log", "BEFORE INSERT", "NEW.type = 'QuoteStatusChanged'")]
    [InlineData("event_log", "BEFORE INSERT", "NEW.type = 'JobOpened'")]
    public async Task BR6_AnyWriteFails_NothingIsWritten(string table, string when, string condition)
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var quote = await client.SentAsync(token);
        var before = await factory.SnapshotAsync();
        await factory.ExecuteAsync($"""
            CREATE FUNCTION test_refuse() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'refused'; END $$;
            CREATE TRIGGER test_refuse {when} ON {table} FOR EACH ROW WHEN ({condition}) EXECUTE FUNCTION test_refuse();
            """);
        try
        {
            using var response = await client.WinAsync(token, quote.Id, quote.Version, Plan.Equal("2"));
            response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        }
        finally
        {
            await factory.ExecuteAsync($"DROP TRIGGER test_refuse ON {table}; DROP FUNCTION test_refuse();");
        }

        (await factory.SnapshotAsync()).ShouldBe(before);
        await client.WinAsync(token, quote.Id, quote.Version, Plan.Equal("2")).ReadAsync<JobsApi.Won>(); // and it can be tried again
    }

    [Fact]
    public async Task BR6_TenAtOnce_ThenARepeat_LeaveOneJob()
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var quote = await client.SentAsync(token);

        var responses = await factory.RaceAsync(
            quote.Id, [.. Enumerable.Range(0, 10).Select(_ => (Func<Task<HttpResponseMessage>>)(() => client.WinAsync(token, quote.Id, quote.Version, Plan.Equal("2"))))]);

        responses.Select(response => (int)response.StatusCode).Order().ShouldBe([200, .. Enumerable.Repeat(409, 9)]);
        await client.WinAsync(token, quote.Id, quote.Version, Plan.Equal("2")).ReadAsync<QuotesApi.Refused>(HttpStatusCode.Conflict);
        (await factory.ScalarAsync<string>("SELECT (SELECT count(*) FROM jobs) || '/' || (SELECT count(*) FROM revenue_lines)")).ShouldBe("1/2");
        (await factory.ScalarAsync<long>("SELECT count(*) FROM event_log WHERE type = 'JobOpened' AND detail LIKE @d", ("d", $"%quote={quote.Id}"))).ShouldBe(1);
    }

    /// <summary>The second guard: even a quote that somehow became open again cannot open a second job.</summary>
    [Fact]
    public async Task BR6_ASecondJobForTheQuote_IsAConflict()
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var won = await client.WonAsync(token);
        await factory.ExecuteAsync("UPDATE quotes SET status = 'GONDERILDI', closed_at = NULL WHERE id = @id", ("id", won.Id));

        await client.WinAsync(token, won.Id, won.Version).ReadAsync<QuotesApi.Refused>(HttpStatusCode.Conflict);

        (await factory.ScalarAsync<string>("SELECT (SELECT count(*) FROM jobs) || (SELECT status FROM quotes)")).ShouldBe("1GONDERILDI");
    }

    public static TheoryData<string, Plan> Plans() => new()
    {
        { "tek", new Plan { FirstMonth = "2027-03" } },
        { "eşit", Plan.Equal("7", "2027-01") },
        { "eşit, 60", Plan.Equal("60", "2028-12") },
        { "elle", Plan.Manual(("2027-06", "94999.99"), ("2026-12", "300000.01")) },
    };

    [Theory]
    [MemberData(nameof(Plans))]
    public async Task Preview_IsWhatIsSaved_AndWritesNothing(string name, Plan plan)
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var quote = await client.SentAsync(token);
        var before = await factory.SnapshotAsync();

        var preview = await client.PreviewAsync(token, quote.Id, quote.Version, plan).ReadAsync<JobsApi.Preview>();
        (await factory.SnapshotAsync()).ShouldBe(before);
        var won = await client.WinAsync(token, quote.Id, quote.Version, plan).ReadAsync<JobsApi.Won>();
        var job = await client.JobAsync(token, won.Job.Id);

        (preview.Total, preview.Difference, preview.Direction).ShouldBe(("395000.00", "0.00", null), name);
        job.Lines.Select(line => new JobsApi.PreviewLine(line.Period, line.Amount)).ShouldBe(preview.Lines);
        (job.Total, job.Distribution).ShouldBe((preview.Total, preview.Distribution));
    }

    [Theory]
    [InlineData("394999.99", "0.01", "short")]
    [InlineData("395000.01", "0.01", "over")]
    public async Task BR9_OneKurusOff_ShowsTheDifference_AndIsNotSaved(string amount, string difference, string direction)
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var quote = await client.SentAsync(token);
        var before = await factory.SnapshotAsync();
        var plan = Plan.Manual(("2026-12", amount));

        var preview = await client.PreviewAsync(token, quote.Id, quote.Version, plan).ReadAsync<JobsApi.Preview>();
        var refused = await client.WinAsync(token, quote.Id, quote.Version, plan).ReadAsync<QuotesApi.Refused>(HttpStatusCode.BadRequest);

        (preview.Total, preview.Difference, preview.Direction).ShouldBe((amount, difference, direction));
        refused.Errors.ShouldBe(new Dictionary<string, string> { ["lines"] = direction });
        (await factory.SnapshotAsync()).ShouldBe(before);
    }

    public static TheoryData<Plan, string, string> BadPlans() => new()
    {
        { new Plan { Distribution = null }, "distribution", "required" },
        { new Plan { Distribution = "AYLIK" }, "distribution", "invalid" },
        { new Plan { FirstMonth = "2026-11" }, "firstMonth", "past" },
        { new Plan { FirstMonth = "2029-01" }, "firstMonth", "out-of-range" },
        { new Plan { FirstMonth = "9999-12" }, "firstMonth", "out-of-range" },
        { Plan.Equal("61"), "count", "out-of-range" },
        { Plan.Manual(), "lines", "required" },
        { Plan.Manual(("9999-12", "395000")), "lines.0.month", "out-of-range" },
        { Plan.Manual(("2026-12", "394999"), ("2026-12", "1")), "lines.1.month", "duplicate" },
        { Plan.Manual(("2026-12", "0")), "lines.0.amount", "out-of-range" },
        { new Plan { Distribution = "ELLE", Lines = null }, "lines", "required" },
        { new Plan { Distribution = "ELLE", Lines = [null!] }, "lines.0.month", "required" },
    };

    [Theory]
    [MemberData(nameof(BadPlans))]
    public async Task BadPlan_IsNamedByField_InPreviewAndSave_AndWritesNothing(Plan plan, string field, string reason)
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var quote = await client.SentAsync(token);
        var before = await factory.SnapshotAsync();

        foreach (var sending in new[] { client.PreviewAsync(token, quote.Id, quote.Version, plan), client.WinAsync(token, quote.Id, quote.Version, plan) })
        {
            (await sending.ReadAsync<QuotesApi.Refused>(HttpStatusCode.BadRequest)).Errors![field].ShouldBe(reason);
        }

        (await factory.SnapshotAsync()).ShouldBe(before);
    }

    /// <summary>"This month" is Istanbul's: December until 21:00 UTC on the 31st, January from then on.</summary>
    [Fact]
    public async Task FirstMonth_TurnsAtIstanbulMidnight()
    {
        factory.Clock.Reset(new DateTimeOffset(2026, 12, 31, 20, 59, 59, TimeSpan.Zero));
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var quote = await client.SentAsync(token);

        (await client.DetailAsync(token, quote.Id)).ThisMonth.ShouldBe("2026-12");
        await client.PreviewAsync(token, quote.Id, quote.Version, new Plan { FirstMonth = "2026-12" }).ReadAsync<JobsApi.Preview>();
        (await client.PreviewAsync(token, quote.Id, quote.Version, new Plan { FirstMonth = "2029-01" }).ReadAsync<QuotesApi.Refused>(HttpStatusCode.BadRequest))
            .Errors.ShouldBe(new Dictionary<string, string> { ["firstMonth"] = "out-of-range" });
        factory.Clock.Advance(TimeSpan.FromSeconds(1));
        (await client.DetailAsync(token, quote.Id)).ThisMonth.ShouldBe("2027-01");
        (await client.WinAsync(token, quote.Id, quote.Version, new Plan { FirstMonth = "2026-12" }).ReadAsync<QuotesApi.Refused>(HttpStatusCode.BadRequest))
            .Errors.ShouldBe(new Dictionary<string, string> { ["firstMonth"] = "past" });
        await client.WinAsync(token, quote.Id, quote.Version, new Plan { FirstMonth = "2029-01" }).ReadAsync<JobsApi.Won>();

        (await client.DetailAsync(token, quote.Id)).ClosedOn.ShouldBe(new DateOnly(2027, 1, 1));
    }
}
