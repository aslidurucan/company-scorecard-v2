using System.Net;
using System.Net.Http.Json;

namespace Scorecard.IntegrationTests;

/// <summary>Password links as the client calls them (spec 0011).</summary>
public static class PasswordResetsApi
{
    public const string NewPassword = "yepyeni-parola-1";
    public const string InvalidType = "urn:scorecard:password-resets:invalid";

    public sealed record Ready(string Token, DateTimeOffset ExpiresAt);

    public sealed record Pending(Guid Id, DateTimeOffset ExpiresAt);

    public sealed record Preview(string OrganizationName, string Name, string Email);

    public static Task<HttpResponseMessage> ResetLinkAsync(this HttpClient client, string token, object id, int? version = 0, Guid? pendingId = null) =>
        client.SendJsonAsync(HttpMethod.Post, $"/api/users/{id}/password-reset", new { version, pendingId }, token);

    /// <summary>A link made from the user's present state, as their screen shows it.</summary>
    public static async Task<Ready> LinkedAsync(this HttpClient client, string token, Guid id)
    {
        var shown = await client.UserAsync(token, id);
        return await client.ResetLinkAsync(token, id, shown.Version, shown.PasswordReset?.Id).ReadAsync<Ready>();
    }

    public static Task<HttpResponseMessage> PreviewResetAsync(this HttpClient client, string? link) =>
        client.PostAsJsonAsync("/api/password-resets/preview", new { token = link }, TestContext.Current.CancellationToken);

    public static Task<HttpResponseMessage> CompleteResetAsync(this HttpClient client, string? link, string? password = NewPassword) =>
        client.PostAsJsonAsync("/api/password-resets/complete", new { token = link, password }, TestContext.Current.CancellationToken);

    public static async Task<bool> WorksAsync(this HttpClient client, Ready link) => await client.PreviewResetAsync(link.Token).StatusAsync() == HttpStatusCode.OK;
}
