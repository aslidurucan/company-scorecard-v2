using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>Spec 0002, AC-10: organization and role come only from a token the server signed.</summary>
[Trait("Category", "Integration")]
public class TokenTamperTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task TamperedTenantOrRole_Returns401()
    {
        using var client = factory.CreateApiClient();
        var (viewer, _, _) = await client.SignInAsync("goruntuleyici@kuzey.test");
        var (boreasOwner, _, _) = await client.SignInAsync("sahip@boreas.test");
        var boreasTenant = Payload(boreasOwner)["tid"]!.GetValue<string>();

        var otherTenant = WithPayload(viewer, payload => payload["tid"] = boreasTenant);
        var otherRole = WithPayload(viewer, payload => payload["role"] = "sahip");

        (await client.GetScorecardAsync(viewer)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetScorecardAsync(otherTenant)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.GetScorecardAsync(otherRole)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task WrongSignatureOrAlgorithm_Returns401()
    {
        using var client = factory.CreateApiClient();
        var (token, _, _) = await client.SignInAsync("goruntuleyici@kuzey.test");
        var claims = Payload(token);

        var otherKey = Sign(claims, "another-signing-key-that-is-long-enough-0123456789", SecurityAlgorithms.HmacSha256);
        var hs512 = SignManually(claims, ApiFactory.SigningKey, "HS512"); // the right key, an algorithm not allowed
        var unsigned = Base64Url("""{"alg":"none","typ":"JWT"}""") + "." + token.Split('.')[1] + ".";

        (await client.GetScorecardAsync(otherKey)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.GetScorecardAsync(hs512)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.GetScorecardAsync(unsigned)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private static JsonObject Payload(string token) =>
        JsonNode.Parse(Base64UrlEncoder.Decode(token.Split('.')[1]))!.AsObject();

    /// <summary>Changes the payload and keeps the original header and signature.</summary>
    private static string WithPayload(string token, Action<JsonObject> change)
    {
        var parts = token.Split('.');
        var payload = Payload(token);
        change(payload);
        return parts[0] + "." + Base64Url(payload.ToJsonString()) + "." + parts[2];
    }

    private static string Sign(JsonObject claims, string key, string algorithm) => new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }
        .CreateToken(claims.ToJsonString(), new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)), algorithm));

    /// <summary>The library refuses HS512 with a key under 512 bits; HMAC-SHA512 by hand is what an attacker would do.</summary>
    private static string SignManually(JsonObject claims, string key, string algorithm)
    {
        var unsigned = Base64Url($"{{\"alg\":\"{algorithm}\",\"typ\":\"JWT\"}}") + "." + Base64Url(claims.ToJsonString());
        var signature = System.Security.Cryptography.HMACSHA512.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(unsigned));
        return unsigned + "." + Base64UrlEncoder.Encode(signature);
    }

    private static string Base64Url(string json) => Base64UrlEncoder.Encode(json);
}
