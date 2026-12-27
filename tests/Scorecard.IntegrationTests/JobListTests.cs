using System.Net;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0006, AC-16: the list of jobs, its order and pages.</summary>
[Trait("Category", "Integration")]
public class JobListTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task List_ShowsEveryField_NewestFirst()
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var none = await client.JobsAsync(token);
        (none.Count, none.Items.Count, none.Next).ShouldBe((0, 0, null));
        var first = await client.WonAsync(token);
        var second = await client.WonAsync(token, new QuotesApi.Form { Title = "Depo", CustomerTitle = "Vega", Amount = "10" }, JobsApi.Plan.Equal("5"));

        var list = await client.JobsAsync(token);

        (list.Count, list.Next).ShouldBe((2, null));
        list.Items.ShouldBe(
        [
            new JobsApi.Row(second.Job.Id, "İŞ-002", "Depo", "Vega", "10.00", "ESIT_TAKSIT", 5, "AKTIF", "Derya Akın"),
            new JobsApi.Row(first.Job.Id, "İŞ-001", "Pompa bakımı", "İnci Gıda", "395000.00", "TEK_SEFERLIK", 1, "AKTIF", "Derya Akın"),
        ]);
    }

    [Fact]
    public async Task List_51Jobs_ShowsFiftyThenTheLast()
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        for (var i = 0; i < 51; i++)
        {
            await client.WonAsync(token);
        }

        var first = await client.JobsAsync(token);
        var second = await client.JobsAsync(token, "?before=" + first.Next);

        first.Items.Count.ShouldBe(50);
        first.Items.Concat(second.Items).Select(job => job.Number).ShouldBe(Enumerable.Range(1, 51).Reverse().Select(n => $"İŞ-{n:000}"));
        (first.Count, second.Count, second.Next).ShouldBe((51, 51, null));
    }

    [Theory]
    [InlineData("x")]
    [InlineData("-1")]
    [InlineData("99999999999")]
    public async Task List_UnreadableCursor_Is400(string before)
    {
        using var client = factory.CreateApiClient();

        (await client.GetAsync("/api/jobs?before=" + before, await client.TokenAsync("sahip@boreas.test")).ReadAsync<QuotesApi.Refused>(HttpStatusCode.BadRequest))
            .Errors.ShouldBe(new Dictionary<string, string> { ["before"] = "invalid" });
    }
}
