using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Scorecard.Application.Identity;
using Scorecard.Domain.Identity;

namespace Scorecard.Infrastructure.Identity;

/// <summary>
/// ASP.NET Core's PasswordHasher (PBKDF2, per-hash salt): a strong one-way hash (spec 0002, Req 11).
/// An unknown e-mail verifies a dummy hash of a random secret, so it costs what a real one does (Req 2).
/// </summary>
public sealed class PasswordVerifier : IPasswordVerifier
{
    private static readonly PasswordHasher<User> Hasher = new();
    private static readonly Lazy<string> DummyHash =
        new(() => Hasher.HashPassword(null!, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))));

    public static string Hash(string password) => Hasher.HashPassword(null!, password);

    public bool Verify(User? user, string password)
    {
        var result = Hasher.VerifyHashedPassword(user!, user?.PasswordHash ?? DummyHash.Value, password);
        return user is not null && result != PasswordVerificationResult.Failed;
    }
}
