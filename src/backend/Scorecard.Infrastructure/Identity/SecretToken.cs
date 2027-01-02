using System.Security.Cryptography;
using System.Text;

namespace Scorecard.Infrastructure.Identity;

/// <summary>
/// A secret handed out once — a refresh token, an invitation link or a password link: 256 random bits, of which only the
/// SHA-256 hash is stored (spec 0002, Req 11; spec 0008, Req 3; spec 0011, Req 3). Random and long: an unsalted hash is enough.
/// </summary>
public static class SecretToken
{
    public static string New() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
