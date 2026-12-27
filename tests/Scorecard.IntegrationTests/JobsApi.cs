using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Closing quotes and reading jobs as the client does (spec 0006).</summary>
public static class JobsApi
{
    public sealed record JobRef(Guid Id, string Number);

    public sealed record Won(Guid Id, string Number, int Version, JobRef Job);

    public sealed record PlanRow(string? Month, string? Amount);

    /// <summary>The distribution form; by default all in this month (clock: 2026-12-20).</summary>
    public sealed record Plan
    {
        public int? Version { get; init; }

        public string? Distribution { get; init; } = "TEK_SEFERLIK";

        public string? FirstMonth { get; init; } = "2026-12";

        public string? Count { get; init; }

        public IReadOnlyList<PlanRow>? Lines { get; init; }

        public static Plan Equal(string count, string firstMonth = "2026-12") => new() { Distribution = "ESIT_TAKSIT", FirstMonth = firstMonth, Count = count };

        public static Plan Manual(params (string Month, string Amount)[] rows) =>
            new() { Distribution = "ELLE", FirstMonth = null, Lines = [.. rows.Select(row => new PlanRow(row.Month, row.Amount))] };
    }

    public sealed record PreviewLine(string Period, string Amount);

    public sealed record Preview(string Distribution, IReadOnlyList<PreviewLine> Lines, string Total, string Difference, string? Direction);

    public sealed record Row(
        Guid Id, string Number, string Title, string Customer, string ContractAmount, string Distribution, int LineCount, string Status, string? Owner);

    public sealed record Listed(int Count, IReadOnlyList<Row> Items, string? Next);

    public sealed record Line(string Period, string Amount, string Status);

    public sealed record SourceQuote(Guid Id, string Number, int Revision);

    public sealed record Detail(
        Guid Id, string Number, string Title, string Customer, string ContractAmount, string Distribution, string Status, DateOnly OpenedOn,
        IReadOnlyList<Line> Lines, string Total, string? Owner, SourceQuote? Quote);

    public static Task<HttpResponseMessage> WinAsync(this HttpClient client, string token, Guid id, int version, Plan? plan = null) =>
        client.SendJsonAsync(HttpMethod.Post, $"/api/quotes/{id}/win", (plan ?? new Plan()) with { Version = version }, token);

    public static Task<HttpResponseMessage> PreviewAsync(this HttpClient client, string token, Guid id, int version, Plan? plan = null) =>
        client.SendJsonAsync(HttpMethod.Post, $"/api/quotes/{id}/win/preview", (plan ?? new Plan()) with { Version = version }, token);

    public static Task<HttpResponseMessage> LoseAsync(
        this HttpClient client, string token, Guid id, int version, string? reason = "FIYAT", string? note = null) =>
        client.SendJsonAsync(HttpMethod.Post, $"/api/quotes/{id}/lose", new { version, reason, note }, token);

    public static Task<HttpResponseMessage> AbandonAsync(this HttpClient client, string token, Guid id, int version, string? note = null) =>
        client.SendJsonAsync(HttpMethod.Post, $"/api/quotes/{id}/abandon", new { version, note }, token);

    /// <summary>A quote opened, sent and won.</summary>
    public static async Task<Won> WonAsync(this HttpClient client, string token, QuotesApi.Form? form = null, Plan? plan = null)
    {
        var sent = await client.SentAsync(token, form);
        return await client.WinAsync(token, sent.Id, sent.Version, plan).ReadAsync<Won>();
    }

    public static async Task<QuotesApi.Saved> LostAsync(this HttpClient client, string token, QuotesApi.Form? form = null)
    {
        var sent = await client.SentAsync(token, form);
        return await client.LoseAsync(token, sent.Id, sent.Version).ReadAsync<QuotesApi.Saved>();
    }

    public static async Task<QuotesApi.Saved> AbandonedAsync(this HttpClient client, string token, QuotesApi.Form? form = null)
    {
        var opened = await client.OpenedAsync(token, form);
        return await client.AbandonAsync(token, opened.Id, opened.Version).ReadAsync<QuotesApi.Saved>();
    }

    public static Task<Detail> JobAsync(this HttpClient client, string token, Guid id) => client.GetAsync($"/api/jobs/{id}", token).ReadAsync<Detail>();

    public static Task<Listed> JobsAsync(this HttpClient client, string token, string query = "") =>
        client.GetAsync("/api/jobs" + query, token).ReadAsync<Listed>();

    /// <summary>Status, headers and body as one text, so equal answers are byte-equal.</summary>
    public static async Task<string> AnswerAsync(this Task<HttpResponseMessage> sending)
    {
        using var response = await sending;
        var headers = string.Join('\n', response.Headers.Concat(response.Content.Headers)
            .Where(header => header.Key != "Date")
            .OrderBy(header => header.Key, StringComparer.Ordinal)
            .Select(header => $"{header.Key}: {string.Join(',', header.Value)}"));
        return $"{(int)response.StatusCode} \n{headers}\n{await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}";
    }

    /// <summary>Everything a refused outcome must leave as it was.</summary>
    public static async Task<string> SnapshotAsync(this ApiFactory factory) => await factory.ScalarAsync<string>(
        """
        SELECT concat_ws('|',
            (SELECT string_agg(q::text, ';' ORDER BY id) FROM quotes q),
            (SELECT string_agg(r::text, ';' ORDER BY id) FROM quote_revisions r),
            (SELECT count(*) FROM jobs), (SELECT count(*) FROM revenue_lines),
            (SELECT count(*) FROM event_log WHERE type LIKE 'Quote%' OR type = 'JobOpened'))
        """);

    /// <summary>
    /// A real race, every time: the test holds the quote's row until every request has read the same version and is
    /// blocked on it, then lets them go.
    /// </summary>
    public static async Task<HttpResponseMessage[]> RaceAsync(this ApiFactory factory, Guid quoteId, params Func<Task<HttpResponseMessage>>[] requests)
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
            tries.ShouldBeLessThan(200, "every request should be waiting for the quote's row");
            await Task.Delay(25, ct);
        }

        await hold.RollbackAsync(ct);
        return await Task.WhenAll(running);
    }
}
