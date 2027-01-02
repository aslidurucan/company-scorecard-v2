using System.Net;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0009, AC-7: another organization's user is no different from one that does not exist.</summary>
[Trait("Category", "Integration")]
public class UserAccessTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task OtherOrganizationsUser_SameAnswerAsNone_AndNothingChanges()
    {
        using var client = factory.CreateApiClient();
        var owner = await client.TokenAsync("sahip@boreas.test");
        var kuzey = await client.SignInAsync("sahip@kuzey.test");
        var foreign = await factory.UserIdAsync("sahip@kuzey.test");
        var link = await client.InvitedAsync(kuzey.AccessToken, "kuzeyli@kuzey.test");
        var before = await factory.AccessSnapshotAsync();

        foreach (var send in new Func<object, Task<HttpResponseMessage>>[]
                 {
                     id => client.ChangeRoleAsync(owner, id, "satis", 0),
                     id => client.DisableAsync(owner, id, 0),
                     id => client.EnableAsync(owner, id, 0),
                     id => client.ChangeRoleAsync(owner, id, "yonetici", 9), // the record is looked at before version and field
                 })
        {
            var none = await send(Guid.NewGuid()).AnswerAsync();
            none.ShouldStartWith("404");
            (await send(foreign).AnswerAsync()).ShouldBe(none);
            (await send("bozuk-kimlik").AnswerAsync()).ShouldBe(none);
        }

        (await factory.AccessSnapshotAsync()).ShouldBe(before);
        (await client.GetUsersAsync(kuzey.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.PreviewAsync(link.Token).StatusAsync()).ShouldBe(HttpStatusCode.OK);
    }
}
