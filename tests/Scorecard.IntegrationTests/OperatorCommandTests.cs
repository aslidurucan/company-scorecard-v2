using System.Net;
using Microsoft.Extensions.Configuration;
using Scorecard.Api.Operations;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>
/// Spec 0008, AC-1: the operator's command with its own services, as Program starts it — never the API's. Production,
/// so there is no seed data; only the clock and the output are the test's.
/// </summary>
[Trait("Category", "Integration")]
public class OperatorCommandTests(OperatorCommandTests.ProductionApi api) : IClassFixture<OperatorCommandTests.ProductionApi>, IAsyncLifetime
{
    private const string PublicUrl = "https://karne.example";

    private readonly ApiFactory factory = api.Factory;

    public sealed class ProductionApi : IAsyncLifetime
    {
        public ApiFactory Factory { get; } = new() { EnvironmentName = "Production" };

        public ValueTask InitializeAsync() => Factory.InitializeAsync();

        public ValueTask DisposeAsync() => Factory.DisposeAsync();
    }

    public sealed record Run(int ExitCode, string Output, string Error)
    {
        public string Token => Output.Split("/davet#")[1].Split('\n')[0].Trim();

        public Guid OrganizationId => Guid.Parse(Output.Split("(saklayın): ")[1].Split('\n')[0]);
    }

    public async ValueTask InitializeAsync()
    {
        await factory.ResetAsync();
        await factory.ExecuteAsync("DELETE FROM refresh_tokens; DELETE FROM sessions; DELETE FROM users; DELETE FROM organizations;");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Open_WritesTheOrganizationAndTheInvitation_AndShowsTheLinkOnce()
    {
        var run = await OpenAsync("  İnci Mühendislik ", "Ayşe Şahin", " Ayse@Inci.Test ");

        run.ExitCode.ShouldBe(0);
        run.Error.ShouldBeEmpty();
        run.Output.ShouldContain($"{PublicUrl}/davet#{run.Token}");
        run.Output.ShouldContain("27.12.2026 12:00"); // seven days on, Istanbul time
        run.Token.Length.ShouldBe(43); // 256 bits
        (await factory.ScalarAsync<string>("SELECT name FROM organizations WHERE id = @id", ("id", run.OrganizationId))).ShouldBe("İnci Mühendislik");
        (await factory.ScalarAsync<string>("SELECT concat_ws('|', email, display_name, role) FROM invitations WHERE organization_id = @id", ("id", run.OrganizationId)))
            .ShouldBe("ayse@inci.test|Ayşe Şahin|sahip");
        (await factory.ScalarAsync<long>("SELECT count(*) FROM invitations i WHERE i::text LIKE @t", ("t", $"%{run.Token}%"))).ShouldBe(0);
        (await factory.ScalarAsync<long>("SELECT count(*) FROM users")).ShouldBe(0);
    }

    /// <summary>The whole way: opened, accepted, signed in, and nothing but the owner's own empty organization to see.</summary>
    [Fact]
    public async Task OpenedOrganization_FirstOwnerAcceptsSignsInAndSeesOnlyTheirOwn()
    {
        await OpenAsync("Komşu", "Komşu Sahip", "sahip@komsu.test");
        var opened = await OpenAsync("İnci", "Ayşe Şahin", "ayse@inci.test");
        var renewed = await RunAsync(OperatorCommand.RenewFirst, "--organization", opened.OrganizationId.ToString());
        using var client = factory.CreateApiClient();

        (await client.AcceptAsync(opened.Token).StatusAsync()).ShouldBe(HttpStatusCode.NotFound); // renewed: the first link is dead
        (await client.AcceptAsync(renewed.Token).StatusAsync()).ShouldBe(HttpStatusCode.NoContent);

        using var login = await client.LoginAsync("ayse@inci.test", InvitationsApi.Password);
        var session = await login.SignedInAsync();
        (session.Profile.Role, session.Profile.OrganizationName).ShouldBe(("Sahip", "İnci"));
        (await client.UserRowsAsync(session.AccessToken)).ShouldHaveSingleItem().Email.ShouldBe("ayse@inci.test");
        (await client.ListedAsync(session.AccessToken)).HasAny.ShouldBeFalse();
    }

    [Theory]
    [InlineData(" ", "Ayşe Şahin", "ayse@inci.test", "--name: boş olamaz.")]
    [InlineData("İnci", " ", "ayse@inci.test", "--owner-name: boş olamaz.")]
    [InlineData("İnci", "Ayşe Şahin", " ", "--owner-email: boş olamaz.")]
    [InlineData("İnci", "Ayşe Şahin", "ayse.inci.test", "--owner-email: geçersiz.")]
    public async Task Open_WithInvalidInput_WritesNothingAndSaysWhy(string name, string ownerName, string email, string reason)
    {
        var run = await OpenAsync(name, ownerName, email);

        await ShouldHaveRefusedAsync(run, reason);
    }

    [Theory]
    [InlineData(200, 0)]
    [InlineData(201, 1)]
    public async Task Open_NameLimit(int length, int exitCode) =>
        (await OpenAsync(new string('k', length), "Ayşe Şahin", "ayse@inci.test")).ExitCode.ShouldBe(exitCode);

    [Fact]
    public async Task Open_WithAUsersEmail_WritesNothing()
    {
        var first = await OpenAsync("Kuzey", "Ali Ak", "ali@kuzey.test");
        await factory.ExecuteAsync(
            "INSERT INTO users (id, organization_id, email, display_name, role, password_hash) VALUES (gen_random_uuid(), @o, 'ali@kuzey.test', 'Ali Ak', 'sahip', 'x'); "
            + "DELETE FROM invitations;", ("o", first.OrganizationId));

        var run = await OpenAsync("İnci", "Ali Ak", "ALI@kuzey.test");

        run.ExitCode.ShouldBe(1);
        run.Error.Trim().ShouldBe("Hata: kurum açılmadı. --owner-email: bu e-posta zaten bir kullanıcıya ait.");
        (await factory.ScalarAsync<long>("SELECT count(*) FROM organizations")).ShouldBe(1);
        (await factory.ScalarAsync<long>("SELECT count(*) FROM invitations")).ShouldBe(0);
    }

    [Fact]
    public async Task Open_WithATakenName_WarnsAndOpens()
    {
        await OpenAsync("İnci", "Ayşe Şahin", "ayse@inci.test");

        var second = await OpenAsync("İnci", "Can Er", "can@inci.test");

        second.ExitCode.ShouldBe(0);
        second.Error.Trim().ShouldBe("Uyarı: aynı adla başka bir kurum daha var.");
        (await factory.ScalarAsync<long>("SELECT count(*) FROM organizations WHERE name = 'İnci'")).ShouldBe(2);
    }

    /// <summary>One transaction: when the invitation cannot be written, the organization is not there either.</summary>
    [Theory]
    [InlineData("invitations")]
    [InlineData("event_log")]
    public async Task Open_WhenAPartCannotBeWritten_LeavesNothing(string table)
    {
        await factory.ExecuteAsync(
            "CREATE FUNCTION test_refuse() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'refused'; END $$; "
            + $"CREATE TRIGGER test_refuse BEFORE INSERT ON {table} FOR EACH ROW EXECUTE FUNCTION test_refuse();");
        try
        {
            var run = await OpenAsync("İnci", "Ayşe Şahin", "ayse@inci.test");

            await ShouldHaveRefusedAsync(run, "SQLSTATE P0001");
        }
        finally
        {
            await factory.ExecuteAsync($"DROP TRIGGER test_refuse ON {table}; DROP FUNCTION test_refuse();");
        }
    }

    [Fact]
    public async Task RenewFirst_ReplacesTheLink_EvenAfterItExpired()
    {
        var opened = await OpenAsync("İnci", "Ayşe Şahin", "ayse@inci.test");
        var oldHash = await HashAsync(opened.OrganizationId);
        factory.Clock.Advance(TimeSpan.FromDays(8));

        var renewed = await RunAsync(OperatorCommand.RenewFirst, "--organization", opened.OrganizationId.ToString());

        renewed.ExitCode.ShouldBe(0);
        renewed.Token.ShouldNotBe(opened.Token);
        renewed.Output.ShouldContain("04.01.2027 12:00");
        (await HashAsync(opened.OrganizationId)).ShouldNotBe(oldHash);
        (await factory.ScalarAsync<long>("SELECT count(*) FROM invitations")).ShouldBe(1);
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("malformed")]
    [InlineData("has-user")]
    public async Task RenewFirst_IsRefused(string which)
    {
        var opened = await OpenAsync("İnci", "Ayşe Şahin", "ayse@inci.test");
        var hash = await HashAsync(opened.OrganizationId);
        if (which == "has-user")
        {
            await factory.ExecuteAsync(
                "INSERT INTO users (id, organization_id, email, display_name, role, password_hash) VALUES (gen_random_uuid(), @o, 'can@inci.test', 'Can', 'sahip', 'x')",
                ("o", opened.OrganizationId));
        }

        var run = await RunAsync(OperatorCommand.RenewFirst, "--organization", which switch
        {
            "unknown" => Guid.NewGuid().ToString(),
            "malformed" => "bozuk",
            _ => opened.OrganizationId.ToString(),
        });

        run.ExitCode.ShouldBe(1);
        run.Output.ShouldBeEmpty();
        run.Error.Trim().Split('\n').ShouldHaveSingleItem().ShouldStartWith("Hata: ");
        (await HashAsync(opened.OrganizationId)).ShouldBe(hash);
    }

    [Theory]
    [InlineData("open-organisation")]
    [InlineData("open-organization")]
    [InlineData("open-organization", "--name", "İnci", "--owner-name", "Ayşe")]
    [InlineData("open-organization", "--name", "İnci", "--owner-name", "Ayşe", "--owner-email")]
    [InlineData("open-organization", "--name", "--owner-name", "Ayşe", "--owner-email", "a@b", "x")]
    [InlineData("open-organization", "--name", "İnci", "--name", "Can", "--owner-name", "Ayşe", "--owner-email", "a@b")]
    [InlineData("renew-first-invitation", "--name", "İnci")]
    public async Task WrongUsage_Exits2(params string[] args)
    {
        var run = await RunAsync(args);

        run.ExitCode.ShouldBe(2);
        run.Output.ShouldBeEmpty();
        run.Error.ShouldStartWith("Kullanım:");
        (await factory.ScalarAsync<long>("SELECT count(*) FROM organizations")).ShouldBe(0);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("karne.example")]
    [InlineData("http://karne.example")]
    [InlineData("https://karne.example/alt?x=1")]
    public async Task Open_WithoutASafePublicUrl_WritesNothing(string? url)
    {
        var run = await RunWithAsync(factory, Settings(factory, url), OpenArgs("İnci", "Ayşe Şahin", "ayse@inci.test"));

        await ShouldHaveRefusedAsync(run, "App__PublicUrl");
    }

    [Fact]
    public async Task Open_LocalHttpAddress_IsAccepted() =>
        (await RunWithAsync(factory, Settings(factory, "http://127.0.0.1:8080"), OpenArgs("İnci", "Ayşe Şahin", "ayse@inci.test")))
            .Output.ShouldContain("http://127.0.0.1:8080/davet#");

    [Fact]
    public async Task DatabaseUnreachable_Exits1_WithOneLine()
    {
        var settings = Settings(factory, PublicUrl);
        settings["ConnectionStrings:Postgres"] = "Host=127.0.0.1;Port=1;Database=x;Username=x;Password=x;Timeout=2";

        var run = await RunWithAsync(factory, settings, OpenArgs("İnci", "Ayşe Şahin", "ayse@inci.test"));

        await ShouldHaveRefusedAsync(run, "veritabanına ulaşılamadı.");
    }

    private async Task ShouldHaveRefusedAsync(Run run, string reason)
    {
        run.ExitCode.ShouldBe(1);
        run.Output.ShouldBeEmpty();
        run.Error.Trim().Split('\n').ShouldHaveSingleItem().ShouldContain(reason); // one line, no stack trace
        (await factory.ScalarAsync<long>("SELECT (SELECT count(*) FROM organizations) + (SELECT count(*) FROM invitations)")).ShouldBe(0);
    }

    private Task<string> HashAsync(Guid organizationId) =>
        factory.ScalarAsync<string>("SELECT token_hash FROM invitations WHERE organization_id = @id", ("id", organizationId));

    private static string[] OpenArgs(string name, string ownerName, string email) =>
        [OperatorCommand.Open, "--name", name, "--owner-name", ownerName, "--owner-email", email];

    private Task<Run> OpenAsync(string name, string ownerName, string email) => RunAsync(OpenArgs(name, ownerName, email));

    /// <summary>The command against a factory's database, for other tests too.</summary>
    internal static Task<Run> RunAsync(ApiFactory factory, params string[] args) => RunWithAsync(factory, Settings(factory, PublicUrl), args);

    private Task<Run> RunAsync(params string[] args) => RunAsync(factory, args);

    private static Dictionary<string, string?> Settings(ApiFactory factory, string? publicUrl) => new()
    {
        ["ConnectionStrings:Postgres"] = factory.PostgresConnectionString,
        ["ConnectionStrings:Redis"] = "127.0.0.1:1", // never opened: the command needs no Redis
        ["Auth:SigningKey"] = ApiFactory.SigningKey,
        ["App:PublicUrl"] = publicUrl,
    };

    private static async Task<Run> RunWithAsync(ApiFactory factory, Dictionary<string, string?> settings, string[] args)
    {
        OperatorCommand.IsCommand(args).ShouldBeTrue();
        await using var output = new StringWriter();
        await using var error = new StringWriter();
        var exitCode = await OperatorCommand.RunAsync(
            args, new ConfigurationBuilder().AddInMemoryCollection(settings).Build(), factory.Clock, output, error, TestContext.Current.CancellationToken);
        return new Run(exitCode, output.ToString(), error.ToString());
    }
}
