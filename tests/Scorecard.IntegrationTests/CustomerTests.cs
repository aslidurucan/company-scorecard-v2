using System.Net;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0004, AC-4 and the customer part of AC-5.</summary>
[Trait("Category", "Integration")]
public class CustomerTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Open_SameTitleInOtherWriting_UsesTheCustomer()
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");

        var first = await client.OpenedAsync(token, new QuotesApi.Form { CustomerTitle = "İnci Gıda" });
        var second = await client.OpenedAsync(token, new QuotesApi.Form { CustomerTitle = " inci  gıda " });

        var (one, two) = (await client.DetailAsync(token, first.Id), await client.DetailAsync(token, second.Id));
        two.CustomerId.ShouldBe(one.CustomerId);
        two.Customer.ShouldBe("İnci Gıda");
    }

    [Fact]
    public async Task Open_TwoAtOnceWithTheSameNewTitle_MakeOneCustomer()
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");

        await Task.WhenAll(
            client.OpenedAsync(token, new QuotesApi.Form { CustomerTitle = "Işık A.Ş." }),
            client.OpenedAsync(token, new QuotesApi.Form { CustomerTitle = "IŞIK a.ş." }));

        (await factory.ScalarAsync<long>("SELECT count(*) FROM customers")).ShouldBe(1);
        (await factory.ScalarAsync<long>("SELECT count(*) FROM quotes")).ShouldBe(2);
    }

    [Theory]
    [InlineData("GIDA", new[] { "İnci Gıda" })]
    [InlineData("nci", new[] { "İnci Gıda" })]
    [InlineData("ışık", new[] { "Işık Metal" })]
    [InlineData("isik", new string[0])]
    [InlineData("%", new string[0])]
    [InlineData("a\0", new string[0])]
    public async Task Search_FollowsTurkishLetters(string text, string[] expected)
    {
        using var client = factory.CreateApiClient();
        var token = await client.TokenAsync("satis@boreas.test");
        await client.OpenedAsync(token, new QuotesApi.Form { CustomerTitle = "İnci Gıda" });
        await client.OpenedAsync(token, new QuotesApi.Form { CustomerTitle = "Işık Metal" });

        var found = await SearchAsync(client, token, text);

        found.Select(customer => customer.Title).ShouldBe(expected);
    }

    [Fact]
    public async Task Search_ReturnsAtMostTenOfTheOwnOrganization()
    {
        using var client = factory.CreateApiClient();
        var (boreas, kuzey) = (await client.TokenAsync("satis@boreas.test"), await client.TokenAsync("satis@kuzey.test"));
        for (var i = 0; i < 11; i++)
        {
            await client.OpenedAsync(boreas, new QuotesApi.Form { CustomerTitle = $"Firma {i:00}" });
        }

        await client.OpenedAsync(kuzey, new QuotesApi.Form { CustomerTitle = "Firma Kuzey" });

        (await SearchAsync(client, boreas, "firma")).Select(customer => customer.Title)
            .ShouldBe(Enumerable.Range(0, 10).Select(i => $"Firma {i:00}"));
        (await SearchAsync(client, kuzey, "firma")).Select(customer => customer.Title).ShouldBe(["Firma Kuzey"]);
    }

    [Fact]
    public async Task Open_WithAnotherOrganizationsCustomer_IsAnsweredLikeAMissingOne()
    {
        using var client = factory.CreateApiClient();
        var (boreas, kuzey) = (await client.TokenAsync("satis@boreas.test"), await client.TokenAsync("satis@kuzey.test"));
        var foreign = await client.DetailAsync(kuzey, (await client.OpenedAsync(kuzey)).Id);

        var refused = await client.OpenAsync(boreas, new QuotesApi.Form { CustomerId = foreign.CustomerId.ToString() })
            .ReadAsync<QuotesApi.Refused>(HttpStatusCode.BadRequest);

        refused.Errors.ShouldBe(new Dictionary<string, string> { ["customer"] = "unknown" });
        (await client.ListedAsync(boreas)).Count.ShouldBe(0);
    }

    private static Task<IReadOnlyList<QuotesApi.Customer>> SearchAsync(HttpClient client, string token, string text) =>
        client.GetAsync("/api/customers?q=" + Uri.EscapeDataString(text), token).ReadAsync<IReadOnlyList<QuotesApi.Customer>>();
}
