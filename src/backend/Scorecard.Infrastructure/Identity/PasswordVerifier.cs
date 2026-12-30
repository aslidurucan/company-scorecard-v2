using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Scorecard.Application.Identity;
using Scorecard.Domain.Identity;

namespace Scorecard.Infrastructure.Identity;

/// <summary>
/// ASP.NET Core's PasswordHasher (PBKDF2, per-hash salt): a strong one-way hash (spec 0002, Req 11).
/// An unknown e-mail verifies a dummy hash of a random secret, so it costs what a real one does (Req 2).
/// The hasher is injected so a test can prove the dummy hash is really verified (VERIFY 0002, L-1).
/// </summary>
public sealed class PasswordVerifier : IPasswordVerifier, IPasswordHashing
{
    private static readonly PasswordHasher<User> DefaultHasher = new();

    private readonly IPasswordHasher<User> hasher;
    private readonly Lazy<string> dummyHash;

    public PasswordVerifier()
        : this(DefaultHasher)
    {
    }

    public PasswordVerifier(IPasswordHasher<User> hasher)
    {
        this.hasher = hasher;
        dummyHash = new(() => hasher.HashPassword(null!, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))));
    }

    public static string Hash(string password) => DefaultHasher.HashPassword(null!, password);

    string IPasswordHashing.Hash(string password) => Hash(password);

    public bool Verify(User? user, string password)
    {
        var result = hasher.VerifyHashedPassword(user!, user?.PasswordHash ?? dummyHash.Value, password);
        return user is not null && result != PasswordVerificationResult.Failed;
    }
}
