using Scorecard.Domain.Identity;
using Shouldly;

namespace Scorecard.UnitTests;

/// <summary>Spec 0011, Req 3 and 4: a link's life, and what setting a new password changes on the user.</summary>
public class PasswordResetTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Instant = TimeSpan.FromTicks(1);

    private readonly User user = User.Create(Guid.NewGuid(), "derya@x.test", "Derya", Role.Satis, "old-hash");

    [Fact]
    public void Create_BelongsToTheUser_AndToWhoMadeIt()
    {
        var owner = Guid.NewGuid();

        var link = PasswordReset.Create(user, "token-hash", owner, Now);

        (link.UserId, link.OrganizationId, link.TokenHash, link.IssuedBy).ShouldBe((user.Id, user.OrganizationId, "token-hash", owner));
        link.Id.ShouldNotBe(PasswordReset.Create(user, "token-hash", owner, Now).Id);
        PasswordReset.Create(user, "token-hash", issuedBy: null, Now).IssuedBy.ShouldBeNull(); // the operator
    }

    /// <summary>AC-5: the instant before the 24th hour ends is good, the end itself is not.</summary>
    [Fact]
    public void IsValid_UntilTheInstantBeforeTwentyFourHoursEnd()
    {
        var link = PasswordReset.Create(user, "token-hash", null, Now);
        var end = Now + TimeSpan.FromHours(24);

        link.ExpiresAt.ShouldBe(end);
        link.IsValid(end - Instant).ShouldBeTrue();
        link.IsValid(end).ShouldBeFalse();
        link.IsValid(end + Instant).ShouldBeFalse();
    }

    [Fact]
    public void ChangePassword_RaisesTheVersion_AndKeepsTheRest()
    {
        user.ChangePassword("new-hash");

        (user.PasswordHash, user.Version, user.Role, user.IsActive).ShouldBe(("new-hash", 1, Role.Satis, true));
    }
}
