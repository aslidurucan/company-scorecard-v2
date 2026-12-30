using System.Net;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0002, AC-1 and AC-2.</summary>
[Trait("Category", "Integration")]
public class LoginTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Login_SeededUser_ReturnsProfileAndSession()
    {
        using var client = factory.CreateApiClient();

        using var response = await client.LoginAsync("sahip@boreas.test", ApiFactory.SeedPassword);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.SignedInAsync();
        body.AccessToken.ShouldNotBeNullOrWhiteSpace();
        body.ExpiresAt.ShouldBe(ApiFactory.Now.AddMinutes(15));
        // Field by field: the profile now carries a list (plan 0003, L-1); the permissions are the role's (spec 0003).
        body.Profile.Name.ShouldBe("Selim Boreas");
        body.Profile.Role.ShouldBe("Sahip");
        body.Profile.OrganizationName.ShouldBe("Boreas Mühendislik");
        body.Profile.Permissions.ShouldBe(["expenses.read", "jobs.read", "quotes.read", "quotes.write", "scorecard.read", "targets.write", "users.read", "users.write"]);

        var cookie = response.RefreshSetCookie();
        cookie.ShouldNotBeNull();
        cookie.ShouldContain("path=/", Case.Insensitive);
        cookie.ShouldContain("secure", Case.Insensitive);
        cookie.ShouldContain("samesite=strict", Case.Insensitive);
        cookie.ShouldContain("httponly", Case.Insensitive);
        cookie.ShouldNotContain("domain=", Case.Insensitive); // __Host- prefix rules
        response.RefreshToken().ShouldNotBeNullOrWhiteSpace();
    }

    /// <summary>
    /// Spec 0005, CB-2: signing in and refreshing both carry the role's whole list, for every role. The lists are
    /// written out here, not derived from RolePermissions, so a wrong matrix turns this test red.
    /// </summary>
    [Theory]
    [InlineData("sahip", "expenses.read jobs.read quotes.read quotes.write scorecard.read targets.write users.read users.write")]
    [InlineData("satis", "jobs.read quotes.read quotes.write scorecard.read")]
    [InlineData("finans", "expenses.read jobs.read quotes.read scorecard.read")]
    [InlineData("goruntuleyici", "scorecard.read")]
    public async Task Profile_CarriesExactlyTheRolesPermissions(string role, string expected)
    {
        using var client = factory.CreateApiClient();

        var (_, refreshToken, signedIn) = await client.SignInAsync($"{role}@boreas.test");
        using var refresh = await client.RefreshAsync(refreshToken);
        var refreshed = await refresh.SignedInAsync();

        signedIn.Profile.Permissions.ShouldBe(expected.Split(' '));
        refreshed.Profile.Permissions.ShouldBe(expected.Split(' '));
    }

    /// <summary>
    /// The server runs in tr-TR: culture-sensitive lowering would turn "SAHIP" into "sahıp" and miss the user
    /// (AC-1, the İ/ı case).
    /// </summary>
    [Theory]
    [InlineData("SAHIP@BOREAS.TEST")]
    [InlineData("  Sahip@Boreas.Test ")]
    public async Task Login_EmailCaseAndSpaces_Succeeds(string email)
    {
        using var client = factory.CreateApiClient();

        using var response = await client.LoginAsync(email, ApiFactory.SeedPassword);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.SignedInAsync()).Profile.Name.ShouldBe("Selim Boreas");
    }

    [Fact]
    public async Task Login_WrongUnknownEmpty_SameStatusBodyHeaders()
    {
        using var client = factory.CreateApiClient();

        var answers = new List<(HttpStatusCode Status, string Body, string Headers, string? Cookie)>();
        foreach (var (email, password) in new (string?, string?)[]
                 {
                     ("sahip@boreas.test", "wrong-password-1234"),
                     ("nobody@boreas.test", "wrong-password-1234"),
                     ("", ""),
                     (null, null),
                 })
        {
            using var response = await client.LoginAsync(email, password);
            answers.Add((
                response.StatusCode,
                await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken),
                HeaderShape(response),
                response.RefreshSetCookie()));
        }

        answers.ShouldAllBe(answer => answer.Status == HttpStatusCode.Unauthorized);
        answers.Select(answer => answer.Body).Distinct().Count().ShouldBe(1);
        answers.Select(answer => answer.Headers).Distinct().Count().ShouldBe(1);
        answers.ShouldAllBe(answer => answer.Cookie == null);
        answers[0].Body.ShouldContain("urn:scorecard:auth:invalid-credentials");
        answers[0].Body.ShouldContain("E-posta veya parola hatalı.");
    }

    [Fact]
    public async Task Login_MalformedBody_IsTheSameFailure()
    {
        using var client = factory.CreateApiClient();
        using var content = new StringContent("{not json", System.Text.Encoding.UTF8, "application/json");

        using var response = await client.PostAsync(new Uri("/api/auth/login", UriKind.Relative), content, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await response.ProblemAsync()).Type.ShouldBe("urn:scorecard:auth:invalid-credentials");
    }

    /// <summary>The deterministic proof of equal cost: an unknown e-mail and empty fields still verify a hash.</summary>
    [Fact]
    public async Task Login_UnknownEmail_StillVerifiesHash()
    {
        using var client = factory.CreateApiClient();

        var before = factory.PasswordVerifier.Calls;
        using (await client.LoginAsync("nobody@boreas.test", "whatever-password"))
        {
        }

        factory.PasswordVerifier.Calls.ShouldBe(before + 1);

        using (await client.LoginAsync("", ""))
        {
        }

        factory.PasswordVerifier.Calls.ShouldBe(before + 2);
    }

    private static string HeaderShape(HttpResponseMessage response) => string.Join(
        ',',
        response.Headers.Concat(response.Content.Headers)
            .Where(header => header.Key is not "Date")
            .Select(header => header.Key + (header.Key is "Content-Length" ? string.Empty : "=" + string.Join(';', header.Value)))
            .Order(StringComparer.Ordinal));
}
