using System.Net;
using Scorecard.Api.Operations;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0011, AC-3: the operator's command for an organization's only owner, in Production and with its own services.</summary>
[Trait("Category", "Integration")]
public class OwnerPasswordResetCommandTests(OperatorCommandTests.ProductionApi api) : IClassFixture<OperatorCommandTests.ProductionApi>, IAsyncLifetime
{
    private const string Owner = "ayse@inci.test";

    private readonly ApiFactory factory = api.Factory;

    private Guid organization;

    public async ValueTask InitializeAsync()
    {
        await factory.ResetAsync();
        await factory.ExecuteAsync("DELETE FROM refresh_tokens; DELETE FROM sessions; DELETE FROM users; DELETE FROM organizations;");
        var opened = await OperatorCommandTests.RunAsync(factory, OperatorCommand.Open, "--name", "İnci", "--owner-name", "Ayşe Şahin", "--owner-email", Owner);
        organization = opened.OrganizationId;
        using var client = factory.CreateApiClient();
        (await client.AcceptAsync(opened.Token).StatusAsync()).ShouldBe(HttpStatusCode.NoContent);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task OnlyOwner_GetsALinkThatWorks_AndEndsTheOneBefore()
    {
        using var client = factory.CreateApiClient();
        var token = await OwnerTokenAsync(client);
        await client.InvitedAsync(token, "ikinci.sahip@inci.test", "sahip"); // not accepted: no owner yet
        var first = await RunAsync(Owner);

        var second = await RunAsync(" Ayse@Inci.Test ");

        (second.ExitCode, second.Error).ShouldBe((0, string.Empty));
        second.Output.ShouldContain("21.12.2026 12:00"); // a day on, Istanbul time
        second.Output.ShouldContain("https://karne.example/parola-yenile#" + Token(second));
        Token(second).Length.ShouldBe(43); // 256 bits
        (await client.PreviewResetAsync(Token(first)).StatusAsync()).ShouldBe(HttpStatusCode.NotFound);
        (await client.CompleteResetAsync(Token(second)).StatusAsync()).ShouldBe(HttpStatusCode.NoContent);
        (await client.LoginAsync(Owner, PasswordResetsApi.NewPassword)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await factory.ScalarAsync<string>(
            "SELECT string_agg(concat_ws('|', type, coalesce(user_id::text, '-'), detail), ';' ORDER BY id) FROM event_log WHERE type LIKE 'PasswordReset%' AND organization_id = @o",
            ("o", organization))).ShouldBe(string.Join(';', await LinesAsync()));

        async Task<string[]> LinesAsync()
        {
            var id = await factory.UserIdAsync(Owner);
            return [$"PasswordResetLinkCreated|-|user={id} actor=operator", $"PasswordResetLinkCreated|-|user={id} actor=operator", $"PasswordResetCompleted|-|user={id} actor=self"];
        }
    }

    /// <summary>Owners who left do not count; the one left is the only one.</summary>
    [Fact]
    public async Task DisabledSecondOwner_DoesNotCount()
    {
        await AddAsync("can@inci.test", "sahip", disabled: true);

        (await RunAsync(Owner)).ExitCode.ShouldBe(0);
    }

    [Theory]
    [InlineData("unknown", "Bu e-postayla bir kullanıcı yok.")]
    [InlineData("blank", "Bu e-postayla bir kullanıcı yok.")]
    [InlineData("not-owner", "Bu kullanıcı kurumunun sahibi değil; bağlantıyı kurumun sahibi üretir.")]
    [InlineData("disabled", "Bu kullanıcı devre dışı.")]
    [InlineData("another", "Kurumun başka bir etkin sahibi var; bağlantıyı o üretir.")]
    public async Task AnyoneElse_IsRefused_WithTheReason_AndNothingChanges(string which, string reason)
    {
        (await RunAsync(Owner)).ExitCode.ShouldBe(0); // a pending link that must stay as it is
        var email = which switch { "unknown" => "yok@inci.test", "blank" => " ", "not-owner" => "can@inci.test", _ => Owner };
        if (which is "not-owner" or "another")
        {
            await AddAsync("can@inci.test", which == "another" ? "sahip" : "satis");
        }

        if (which == "disabled")
        {
            await factory.ExecuteAsync("UPDATE users SET disabled_at = now() WHERE email = @e", ("e", Owner));
        }

        var before = await factory.AccessSnapshotAsync();

        var run = await RunAsync(email);

        (run.ExitCode, run.Output).ShouldBe((1, string.Empty));
        run.Error.Trim().ShouldBe("Hata: bağlantı üretilmedi. " + reason);
        (await factory.AccessSnapshotAsync()).ShouldBe(before);
    }

    [Theory]
    [InlineData("reset-owner-password")]
    [InlineData("reset-owner-password", "--owner-email")]
    [InlineData("reset-owner-password", "--owner-email", "a@b", "--password", "x")]
    public async Task WrongUsage_Exits2(params string[] args)
    {
        var run = await OperatorCommandTests.RunAsync(factory, args);

        (run.ExitCode, run.Output).ShouldBe((2, string.Empty));
        run.Error.ShouldContain("reset-owner-password --owner-email <e-posta>");
    }

    private static string Token(OperatorCommandTests.Run run) => run.Output.Split("/parola-yenile#")[1].Split('\n')[0].Trim();

    private Task<OperatorCommandTests.Run> RunAsync(string email) =>
        OperatorCommandTests.RunAsync(factory, OperatorCommand.ResetOwnerPassword, "--owner-email", email);

    private static async Task<string> OwnerTokenAsync(HttpClient client)
    {
        using var login = await client.LoginAsync(Owner, InvitationsApi.Password);
        return (await login.SignedInAsync()).AccessToken;
    }

    private Task AddAsync(string email, string role, bool disabled = false) => factory.ExecuteAsync(
        "INSERT INTO users (id, organization_id, email, display_name, role, password_hash, disabled_at) VALUES (gen_random_uuid(), @o, @e, 'Can Er', @r, 'x', CASE WHEN @d THEN now() END)",
        ("o", organization), ("e", email), ("r", role), ("d", disabled));
}
