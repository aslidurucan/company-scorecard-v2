using Scorecard.Domain.Identity;
using Shouldly;

namespace Scorecard.UnitTests;

/// <summary>Spec 0009, Req 1–3: what changes on a user, and the version that tells an old screen from a current one (Req 5).</summary>
public class UserTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);

    private static User Make(Role role = Role.Satis) => User.Create(Guid.NewGuid(), "derya@x.test", "Derya", role, "hash");

    [Fact]
    public void Create_IsActive_AtVersionZero()
    {
        var user = Make();

        (user.IsActive, user.DisabledAt, user.Version).ShouldBe((true, null, 0));
    }

    [Fact]
    public void EveryChange_RaisesTheVersionByOne_AndKeepsTheRest()
    {
        var user = Make();

        user.ChangeRole(Role.Finans);
        (user.Role, user.Version).ShouldBe((Role.Finans, 1));
        user.Disable(Now);
        (user.IsActive, user.DisabledAt, user.Version).ShouldBe((false, Now, 2));
        user.Enable();
        (user.IsActive, user.DisabledAt, user.Version).ShouldBe((true, null, 3));
        (user.Role, user.PasswordHash).ShouldBe((Role.Finans, "hash")); // the old password and role (Req 2)
    }

    [Theory]
    [InlineData(Role.Sahip, true)]
    [InlineData(Role.Satis, false)]
    [InlineData(Role.Finans, false)]
    [InlineData(Role.Goruntuleyici, false)]
    public void IsActiveOwner_OnlyASahipWhoIsNotDisabled(Role role, bool expected)
    {
        var user = Make(role);

        user.IsActiveOwner.ShouldBe(expected);
        user.Disable(Now);
        user.IsActiveOwner.ShouldBeFalse();
    }
}
