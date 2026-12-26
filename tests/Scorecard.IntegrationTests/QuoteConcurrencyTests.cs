using System.Net;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>
/// Spec 0004, AC-12. The race is real and repeatable: the test holds the quote's row, waits until both requests have
/// read the same version and are blocked on it, then lets them go.
/// </summary>
[Trait("Category", "Integration")]
public class QuoteConcurrencyTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private const string Stale = "urn:scorecard:quotes:stale";

    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData("edit")]
    [InlineData("send")]
    [InlineData("revise")]
    public async Task OldVersion_IsRefusedAndWritesNothing(string operation)
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var quote = operation == "revise" ? await client.SentAsync(token) : await client.OpenedAsync(token);
        var before = await client.DetailAsync(token, quote.Id);

        var refused = await RunAsync(client, token, operation, quote.Id, quote.Version - 1).ReadAsync<QuotesApi.Refused>(HttpStatusCode.Conflict);

        refused.Type.ShouldBe(Stale);
        (await client.DetailAsync(token, quote.Id)).ShouldBeEquivalentTo(before);
    }

    [Theory]
    [InlineData("revise", "revise")]
    [InlineData("edit", "send")]
    [InlineData("send", "revise")]
    public async Task TwoAtOnce_OneWinsTheOtherIsStale(string first, string second)
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        var quote = first == "edit" ? await client.OpenedAsync(token) : await client.SentAsync(token);
        if (first == "send")
        {
            quote = await client.ReviseAsync(token, quote.Id, quote.Version).ReadAsync<QuotesApi.Saved>(); // REVİZYONDA: both are allowed
        }

        var before = await client.DetailAsync(token, quote.Id);
        var eventsBefore = await EventsAsync(quote.Id);

        var responses = await RaceAsync(
            quote.Id,
            () => RunAsync(client, token, first, quote.Id, quote.Version),
            () => RunAsync(client, token, second, quote.Id, quote.Version));

        responses.Select(response => (int)response.StatusCode).Order().ShouldBe([200, 409]);
        var loser = responses.Single(response => response.StatusCode == HttpStatusCode.Conflict);
        (await loser.ProblemAsync()).Type.ShouldBe(Stale);
        var after = await client.DetailAsync(token, quote.Id);
        after.Version.ShouldBe(before.Version + 1);
        (after.Revisions.Count - before.Revisions.Count).ShouldBeInRange(0, 1);
        (await EventsAsync(quote.Id)).ShouldBe(eventsBefore + 1);
    }

    private async Task<HttpResponseMessage[]> RaceAsync(Guid quoteId, params Func<Task<HttpResponseMessage>>[] requests)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = new Npgsql.NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync(ct);
        await using var hold = await connection.BeginTransactionAsync(ct);
        await using (var command = new Npgsql.NpgsqlCommand("SELECT 1 FROM quotes WHERE id = @id FOR UPDATE", connection, hold))
        {
            command.Parameters.AddWithValue("id", quoteId);
            await command.ExecuteScalarAsync(ct);
        }

        var running = requests.Select(request => request()).ToArray();
        for (var tries = 0; await factory.ScalarAsync<long>("SELECT count(*) FROM pg_stat_activity WHERE wait_event_type = 'Lock'") < requests.Length; tries++)
        {
            tries.ShouldBeLessThan(200, "both requests should be waiting for the quote's row");
            await Task.Delay(25, ct);
        }

        await hold.RollbackAsync(ct);
        return await Task.WhenAll(running);
    }

    private static Task<HttpResponseMessage> RunAsync(HttpClient client, string token, string operation, Guid id, int version) => operation switch
    {
        "edit" => client.EditAsync(token, id, version, new QuotesApi.Form { Title = "değişti", Amount = "5" }),
        "send" => client.MarkSentAsync(token, id, version),
        _ => client.ReviseAsync(token, id, version),
    };

    private Task<long> EventsAsync(Guid quoteId) =>
        factory.ScalarAsync<long>("SELECT count(*) FROM event_log WHERE detail LIKE @d", ("d", $"quote={quoteId}%"));
}
