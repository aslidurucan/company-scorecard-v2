using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Scorecard.Application.Identity;
using Scorecard.Domain.Identity;

namespace Scorecard.Infrastructure.Identity;

/// <summary>Auth configuration (section <c>Auth</c>). The signing key comes from the environment only.</summary>
public sealed class AuthOptions
{
    public const string Section = "Auth";
    public const string Issuer = "scorecard";
    public const string Audience = "scorecard";
    public const int MinimumKeyBytes = 32; // HS256 needs at least 256 bits

    public string SigningKey { get; set; } = string.Empty;

    public SymmetricSecurityKey CreateKey()
    {
        var bytes = Encoding.UTF8.GetBytes(SigningKey);
        if (bytes.Length < MinimumKeyBytes)
        {
            throw new InvalidOperationException(
                $"Auth:SigningKey is missing or shorter than {MinimumKeyBytes} bytes; the API does not start without it.");
        }

        return new SymmetricSecurityKey(bytes);
    }
}

/// <summary>
/// HS256 access tokens, 15 minutes (ADR-0003). Claims: sub, tid, role, sid — no name. Every time comes from
/// TimeProvider, never the machine clock (plan 0002 round 3 L-1).
/// </summary>
public sealed class JwtTokenIssuer(AuthOptions options, SessionLifetime lifetime) : ITokenIssuer
{
    private readonly SigningCredentials credentials = new(options.CreateKey(), SecurityAlgorithms.HmacSha256);
    private readonly JsonWebTokenHandler handler = new() { SetDefaultTimesOnTokenCreation = false };

    public AccessToken Issue(Guid userId, Guid organizationId, Role role, Guid sessionId, DateTimeOffset now)
    {
        var expires = now + lifetime.Access;
        var token = handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = AuthOptions.Issuer,
            Audience = AuthOptions.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            SigningCredentials = credentials,
            Claims = new Dictionary<string, object>
            {
                [JwtRegisteredClaimNames.Sub] = userId.ToString(),
                ["tid"] = organizationId.ToString(),
                ["role"] = role.Code(),
                ["sid"] = sessionId.ToString(),
            },
        });
        return new AccessToken(token, expires);
    }
}
