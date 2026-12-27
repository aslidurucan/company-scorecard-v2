using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Scorecard.IntegrationTests;

/// <summary>The quote API as the client calls it (spec 0004).</summary>
public static class QuotesApi
{
    public sealed record Saved(Guid Id, string Number, int Version);

    public sealed record Row(
        Guid Id, string Number, int Revision, string Title, string Customer, string Amount, string Status, int AgeDays, bool Expired, string Owner,
        DateOnly? ClosedOn, JobsApi.JobRef? Job);

    public sealed record Rate(int Won, int Lost, int? ByCount, int? ByAmount);

    public sealed record Listed(
        string Total, int Count, int Matching, IReadOnlyList<Row> Items, string? Next, bool HasAny, Rate Rate, IReadOnlyList<string> Quarters);

    public sealed record Revision(int Number, string Amount, DateOnly ValidUntil, string? Note, DateOnly Date);

    public sealed record Detail(
        Guid Id, string Number, string Title, Guid CustomerId, string Customer, Guid OwnerId, string Owner, string Status, int AgeDays,
        bool Expired, int Version, IReadOnlyList<string> Actions, IReadOnlyList<Revision> Revisions,
        IReadOnlyList<string> Outcomes, DateOnly? ClosedOn, string? LossReason, string? ClosingNote, JobsApi.JobRef? Job, string ThisMonth);

    public sealed record Owner(Guid Id, string Name);

    public sealed record Owners(IReadOnlyList<Owner> Selectable, IReadOnlyList<Owner> Filter);

    public sealed record Customer(Guid Id, string Title);

    public sealed record Refused(string Type, string Title, int Status, Dictionary<string, string>? Errors);

    /// <summary>The form's fields with valid defaults (clock: 2026-12-20).</summary>
    public sealed record Form
    {
        public int? Version { get; init; }

        public string? CustomerId { get; init; }

        public string? CustomerTitle { get; init; } = "İnci Gıda";

        public string? Title { get; init; } = "Pompa bakımı";

        public string? Amount { get; init; } = "395000.00";

        public string? ValidUntil { get; init; } = "2027-01-20";

        public string? Note { get; init; }

        public string? OwnerId { get; init; }
    }

    public static async Task<string> TokenAsync(this HttpClient client, string email) => (await client.SignInAsync(email)).AccessToken;

    public static Task<HttpResponseMessage> SendJsonAsync(this HttpClient client, HttpMethod method, string path, object? body, string token)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    public static Task<HttpResponseMessage> OpenAsync(this HttpClient client, string token, Form form) =>
        client.SendJsonAsync(HttpMethod.Post, "/api/quotes", form, token);

    public static Task<HttpResponseMessage> EditAsync(this HttpClient client, string token, Guid id, int version, Form form) =>
        client.SendJsonAsync(HttpMethod.Put, $"/api/quotes/{id}/draft", form with { Version = version }, token);

    public static Task<HttpResponseMessage> MarkSentAsync(this HttpClient client, string token, Guid id, int version) =>
        client.SendJsonAsync(HttpMethod.Post, $"/api/quotes/{id}/send", new { version }, token);

    public static Task<HttpResponseMessage> ReviseAsync(
        this HttpClient client, string token, Guid id, int version, string? amount = "410000.00", string? note = "fiyat güncellendi", string? validUntil = "2027-02-20") =>
        client.SendJsonAsync(HttpMethod.Post, $"/api/quotes/{id}/revisions", new { version, amount, validUntil, note }, token);

    public static async Task<T> ReadAsync<T>(this Task<HttpResponseMessage> sending, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var response = await sending;
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        if (response.StatusCode != expected)
        {
            throw new InvalidOperationException($"Expected {(int)expected}, got {(int)response.StatusCode}: {text}");
        }

        return System.Text.Json.JsonSerializer.Deserialize<T>(text, System.Text.Json.JsonSerializerOptions.Web)!;
    }

    public static Task<Saved> OpenedAsync(this HttpClient client, string token, Form? form = null) =>
        client.OpenAsync(token, form ?? new Form()).ReadAsync<Saved>(HttpStatusCode.Created);

    /// <summary>A quote already marked as sent.</summary>
    public static async Task<Saved> SentAsync(this HttpClient client, string token, Form? form = null)
    {
        var opened = await client.OpenedAsync(token, form);
        return await client.MarkSentAsync(token, opened.Id, opened.Version).ReadAsync<Saved>();
    }

    public static Task<Detail> DetailAsync(this HttpClient client, string token, Guid id) =>
        client.GetAsync($"/api/quotes/{id}", token).ReadAsync<Detail>();

    public static Task<Listed> ListedAsync(this HttpClient client, string token, string query = "") =>
        client.GetAsync("/api/quotes" + query, token).ReadAsync<Listed>();
}
