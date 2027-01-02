using Scorecard.Domain.Common;
using Scorecard.Domain.Identity;
using Shouldly;

namespace Scorecard.UnitTests;

/// <summary>Spec 0008, Req 2–4: an invitation's life, and the rules of what is typed into it.</summary>
public class InvitationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Instant = TimeSpan.FromTicks(1);

    private static readonly Guid Issuer = Guid.NewGuid();

    private static Invitation Invite() =>
        Invitation.Create(Guid.NewGuid(), "  Yeni.Kisi@Boreas.Test ", "Yeni Kişi", Role.Finans, "hash-1", Issuer, Now);

    [Fact]
    public void Create_NormalizesTheEmail_AndLastsSevenDays()
    {
        var invitation = Invite();

        invitation.Email.ShouldBe("yeni.kisi@boreas.test");
        invitation.Role.ShouldBe(Role.Finans);
        invitation.TokenHash.ShouldBe("hash-1");
        invitation.IssuedBy.ShouldBe(Issuer);
        invitation.ExpiresAt.ShouldBe(Now + TimeSpan.FromDays(7));
    }

    [Fact]
    public void IsValid_UntilTheInstantBeforeTheSeventhDayEnds()
    {
        var invitation = Invite();
        var end = Now + TimeSpan.FromDays(7);

        invitation.IsValid(end - Instant).ShouldBeTrue();
        invitation.IsValid(end).ShouldBeFalse(); // the moment it ends it is already invalid
        invitation.IsValid(end + Instant).ShouldBeFalse();
    }

    [Fact]
    public void Renew_ReplacesTheHash_AndStartsSevenDaysAgain()
    {
        var invitation = Invite();
        var later = Now + TimeSpan.FromDays(9); // already expired

        var renewer = Guid.NewGuid();

        invitation.Renew("hash-2", renewer, later);

        invitation.TokenHash.ShouldBe("hash-2");
        invitation.IssuedBy.ShouldBe(renewer); // spec 0009, Req 4: the link is the renewer's now
        invitation.ExpiresAt.ShouldBe(later + TimeSpan.FromDays(7));
        invitation.IsValid(later).ShouldBeTrue();
    }

    [Theory]
    [InlineData(null, FieldReason.Required)]
    [InlineData("", FieldReason.Required)]
    [InlineData("12345678901", FieldReason.TooShort)] // 11
    [InlineData("123456789012", null)]                // 12
    [InlineData("            ", null)]                // spaces are characters: nothing is trimmed from a password
    public void PasswordRule_LowerLimit(string? password, string? reason) => PasswordRule.Check(password).ShouldBe(reason);

    [Theory]
    [InlineData(128, null)]
    [InlineData(129, FieldReason.TooLong)]
    public void PasswordRule_UpperLimit(int length, string? reason) => PasswordRule.Check(new string('p', length)).ShouldBe(reason);

    [Theory]
    [InlineData("A", null)]
    [InlineData("   ", FieldReason.Required)]
    [InlineData(null, FieldReason.Required)]
    public void PersonName_IsRequired(string? name, string? reason) => ReasonFor(name).ShouldBe(reason);

    [Theory]
    [InlineData(200, null)]
    [InlineData(201, FieldReason.TooLong)]
    public void PersonName_IsCountedAfterTrimming(int length, string? reason) =>
        ReasonFor("  " + new string('ş', length) + "  ").ShouldBe(reason);

    private static string? ReasonFor(string? name)
    {
        var errors = new FieldErrors();
        PersonName.Read("name", name, errors);
        return errors.Any ? errors.ToError().Fields["name"] : null;
    }
}
