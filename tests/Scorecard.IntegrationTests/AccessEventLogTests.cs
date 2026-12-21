using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Scorecard.Application.Audit.Contracts;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0003, AC-7 (Req 5): every denial and every single-record not-found is in the event log.</summary>
[Trait("Category", "Integration")]
public class AccessEventLogTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private sealed record Row(string Type, DateTimeOffset OccurredAt, Guid? OrganizationId, Guid? UserId, string Ip, string? Detail);

    [Fact]
    public async Task Denied_IsRecordedWithContext()
    {
        const string ip = "198.51.100.71";
        using var client = factory.CreateApiClient(ip);
        var (token, _, _) = await client.SignInAsync("satis@boreas.test");
        var seller = await factory.UserIdAsync("satis@boreas.test");
        var target = await factory.UserIdAsync("sahip@kuzey.test");

        using var list = await client.GetUsersAsync(token);
        using var detail = await client.GetUserAsync(token, target.ToString());

        list.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        detail.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var rows = await RowsAsync(ip, "AccessDenied");
        var boreas = await OrganizationOfAsync("satis@boreas.test");
        rows.ShouldBe(
        [
            new Row("AccessDenied", ApiFactory.Now, boreas, seller, ip, "function=users.read role=satis record=-"),
            new Row("AccessDenied", ApiFactory.Now, boreas, seller, ip, $"function=users.read role=satis record={target}"),
        ]);
    }

    [Fact]
    public async Task NotFound_IsRecordedWithRecordId()
    {
        const string ip = "198.51.100.72";
        using var client = factory.CreateApiClient(ip);
        var (token, _, _) = await client.SignInAsync("sahip@boreas.test");
        var owner = await factory.UserIdAsync("sahip@boreas.test");
        var kuzeyUser = await factory.UserIdAsync("finans@kuzey.test");
        var missing = Guid.NewGuid();

        (await client.GetUserAsync(token, kuzeyUser.ToString())).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await client.GetUserAsync(token, missing.ToString())).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await client.GetUserAsync(token, "kimlik-degil")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var boreas = await OrganizationOfAsync("sahip@boreas.test");
        (await RowsAsync(ip, "RecordNotFound")).ShouldBe(
        [
            new Row("RecordNotFound", ApiFactory.Now, boreas, owner, ip, $"function=users.read role=sahip record={kuzeyUser}"),
            new Row("RecordNotFound", ApiFactory.Now, boreas, owner, ip, $"function=users.read role=sahip record={missing}"),
            new Row("RecordNotFound", ApiFactory.Now, boreas, owner, ip, "function=users.read role=sahip record=invalid"),
        ]);
    }

    /// <summary>Free text in the URL (here an e-mail and a name) never reaches the record (Req 5, KVKK).</summary>
    [Fact]
    public async Task NoPersonalData()
    {
        const string ip = "198.51.100.73";
        using var client = factory.CreateApiClient(ip);
        var (owner, _, _) = await client.SignInAsync("sahip@boreas.test");
        var (viewer, _, _) = await client.SignInAsync("goruntuleyici@boreas.test");

        (await client.GetUserAsync(owner, "ayla@kuzey.test")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await client.GetUserAsync(viewer, "Ayla Kuzey")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var rows = await RowsAsync(ip, "RecordNotFound", "AccessDenied");
        rows.Count.ShouldBe(2);
        foreach (var row in rows)
        {
            row.Detail.ShouldNotBeNull();
            row.Detail.ShouldEndWith("record=invalid");
            row.Detail.ShouldNotContain("@");
            row.Detail.ShouldNotContain("Ayla");
            row.Detail.ShouldNotContain("Selim");
        }
    }

    /// <summary>Plan 0003, I-2: no record, no answer — the denial is refused as unavailable (fail closed).</summary>
    [Fact]
    public async Task RecorderDown_Returns503()
    {
        await using var broken = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<IAccessEventRecorder, DownRecorder>())));
        using var client = broken.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        var (token, _, _) = await client.SignInAsync("satis@boreas.test");

        using var response = await client.GetUsersAsync(token);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await response.ProblemAsync()).Type.ShouldBe("urn:scorecard:unavailable");
    }

    private sealed class DownRecorder : IAccessEventRecorder
    {
        public Task RecordAsync(AccessEvent accessEvent, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("event log unreachable");
    }

    private Task<Guid> OrganizationOfAsync(string email) =>
        factory.ScalarAsync<Guid>("SELECT organization_id FROM users WHERE email = @e", ("e", email));

    private async Task<List<Row>> RowsAsync(string ip, params string[] types)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(
            "SELECT type, occurred_at, organization_id, user_id, ip, detail FROM event_log WHERE ip = @ip AND type = ANY(@types) ORDER BY id", connection);
        command.Parameters.AddWithValue("ip", ip);
        command.Parameters.AddWithValue("types", types);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = new List<Row>();
        while (await reader.ReadAsync(ct))
        {
            rows.Add(new Row(
                reader.GetString(0),
                reader.GetFieldValue<DateTimeOffset>(1),
                reader.IsDBNull(2) ? null : reader.GetGuid(2),
                reader.IsDBNull(3) ? null : reader.GetGuid(3),
                reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetString(5)));
        }

        return rows;
    }
}
