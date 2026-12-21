using Microsoft.AspNetCore.Identity;
using Scorecard.Domain.Identity;
using Scorecard.Infrastructure.Identity;
using Shouldly;

namespace Scorecard.UnitTests;

/// <summary>
/// Spec 0002, Req 2: an unknown e-mail costs what a registered one does. The adapter itself must
/// verify a real hash for it; counting calls on the port alone does not prove that (VERIFY 0002, L-1).
/// </summary>
public class PasswordVerifierTests
{
    [Fact]
    public void UnknownEmail_VerifiesTheDummyHash_AndFails()
    {
        var hasher = new RecordingHasher();
        var verifier = new PasswordVerifier(hasher);

        // Even if the hasher would accept, no user means no sign-in.
        verifier.Verify(null, "any-password").ShouldBeFalse();

        hasher.Verified.Count.ShouldBe(1);
        hasher.Verified[0].Hash.ShouldBe(hasher.Issued.Single());
        hasher.Verified[0].Password.ShouldBe("any-password");
    }

    [Fact]
    public void UnknownEmail_DummyHashIsMadeOnce()
    {
        var hasher = new RecordingHasher();
        var verifier = new PasswordVerifier(hasher);

        verifier.Verify(null, "one");
        verifier.Verify(null, "two");

        hasher.Issued.Count.ShouldBe(1);
        hasher.Verified.Select(call => call.Hash).ShouldAllBe(hash => hash == hasher.Issued[0]);
    }

    [Fact]
    public void KnownUser_VerifiesTheUsersHash()
    {
        var hasher = new RecordingHasher();
        var verifier = new PasswordVerifier(hasher);
        var user = User.Create(Guid.NewGuid(), "sahip@boreas.test", "Selim Boreas", Role.Sahip, "users-hash");

        verifier.Verify(user, "secret").ShouldBeTrue();

        hasher.Verified.ShouldHaveSingleItem().Hash.ShouldBe("users-hash");
    }

    [Fact]
    public void RealHasher_RoundTrips()
    {
        var verifier = new PasswordVerifier();
        var user = User.Create(Guid.NewGuid(), "sahip@boreas.test", "Selim Boreas", Role.Sahip, PasswordVerifier.Hash("secret"));

        verifier.Verify(user, "secret").ShouldBeTrue();
        verifier.Verify(user, "wrong").ShouldBeFalse();
        verifier.Verify(null, "secret").ShouldBeFalse();
    }

    private sealed class RecordingHasher : IPasswordHasher<User>
    {
        public List<string> Issued { get; } = [];

        public List<(string Hash, string Password)> Verified { get; } = [];

        public string HashPassword(User user, string password)
        {
            var hash = $"dummy-{Issued.Count}";
            Issued.Add(hash);
            return hash;
        }

        public PasswordVerificationResult VerifyHashedPassword(User user, string hashedPassword, string providedPassword)
        {
            Verified.Add((hashedPassword, providedPassword));
            return PasswordVerificationResult.Success;
        }
    }
}
