using System.Net;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0008, AC-7: only the owner, and only the owner's own organization.</summary>
[Trait("Category", "Integration")]
public class InvitationAccessTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private const string Forbidden = """{"type":"urn:scorecard:authz:forbidden","title":"Yetki yok","status":403}""";
    private const string NotFound = """{"type":"urn:scorecard:not-found","title":"Bulunamadı","status":404}""";

    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    /// <summary>The three functions that name an invitation.</summary>
    private static Func<string, Task<HttpResponseMessage>>[] ById(HttpClient client, string token) =>
    [
        id => client.GetAsync($"/api/invitations/{id}", token),
        id => client.RenewAsync(token, id),
        id => client.CancelAsync(token, id),
    ];

    [Theory]
    [InlineData("satis@boreas.test")]
    [InlineData("finans@boreas.test")]
    [InlineData("goruntuleyici@boreas.test")]
    public async Task OtherRoles_Get403_WhateverTheRecord(string email)
    {
        using var client = factory.CreateApiClient();
        var ready = await client.InvitedAsync(await client.TokenAsync("sahip@boreas.test"), "hedef@boreas.test");
        var before = await RowAsync(ready.Id);
        var token = await client.TokenAsync(email);

        var answers = new List<InvitationsApi.Snapshot> { await client.InviteAsync(token, "baska@boreas.test").SnapshotAsync() };
        foreach (var function in ById(client, token))
        {
            foreach (var id in new[] { ready.Id.ToString(), Guid.NewGuid().ToString(), "bozuk" })
            {
                answers.Add(await function(id).SnapshotAsync());
            }
        }

        answers[0].Status.ShouldBe(HttpStatusCode.Forbidden);
        answers[0].Body.ShouldBe(Forbidden);
        answers.ShouldAllBe(answer => answer == answers[0]);
        (await RowAsync(ready.Id)).ShouldBe(before);
        (await factory.ScalarAsync<long>("SELECT count(*) FROM invitations")).ShouldBe(1);
    }

    [Fact]
    public async Task NoSession_Gets401()
    {
        using var client = factory.CreateApiClient();
        var ready = await client.InvitedAsync(await client.TokenAsync("sahip@boreas.test"), "hedef@boreas.test");
        var before = await RowAsync(ready.Id);

        foreach (var function in ById(client, "gecersiz-oturum"))
        {
            (await function(ready.Id.ToString()).StatusAsync()).ShouldBe(HttpStatusCode.Unauthorized);
        }

        (await client.InviteAsync("gecersiz-oturum", "baska@boreas.test").StatusAsync()).ShouldBe(HttpStatusCode.Unauthorized);
        (await RowAsync(ready.Id)).ShouldBe(before);
    }

    [Fact]
    public async Task OtherOrganizationsInvitation_IsTheSame404AsMissingAndMalformed_AndUnchanged()
    {
        using var client = factory.CreateApiClient();
        var kuzey = await client.InvitedAsync(await client.TokenAsync("sahip@kuzey.test"), "gizli@kuzey.test", name: "Gizli Kişi");
        var before = await RowAsync(kuzey.Id);
        var owner = await client.TokenAsync("sahip@boreas.test");

        var answers = new List<InvitationsApi.Snapshot>();
        foreach (var function in ById(client, owner))
        {
            foreach (var id in new[] { kuzey.Id.ToString(), Guid.NewGuid().ToString(), "bozuk" })
            {
                answers.Add(await function(id).SnapshotAsync());
            }
        }

        answers[0].Status.ShouldBe(HttpStatusCode.NotFound);
        answers[0].Body.ShouldBe(NotFound);
        answers.ShouldAllBe(answer => answer == answers[0]);
        (await RowAsync(kuzey.Id)).ShouldBe(before);
        (await client.UserRowsAsync(owner)).ShouldNotContain(row => row.Email == "gizli@kuzey.test");
        await client.InvitedAsync(owner, "gizli@kuzey.test"); // no hint that Kuzey invited the same e-mail
    }

    private Task<string> RowAsync(Guid id) =>
        factory.ScalarAsync<string>("SELECT row_to_json(i)::text FROM invitations i WHERE id = @id", ("id", id));
}
