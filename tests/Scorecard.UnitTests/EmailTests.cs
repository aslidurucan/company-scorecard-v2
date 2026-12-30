using System.Globalization;
using Scorecard.Domain.Identity;
using Shouldly;

namespace Scorecard.UnitTests;

/// <summary>Spec 0002, AC-1: case, surrounding spaces and the Turkish-I trap do not change an e-mail.</summary>
public class EmailTests
{
    [Theory]
    [InlineData("sahip@boreas.test", "sahip@boreas.test")]
    [InlineData("  Sahip@Boreas.Test ", "sahip@boreas.test")]
    [InlineData("SAHIP@BOREAS.TEST", "sahip@boreas.test")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData(null, "")]
    public void Normalize_TrimsAndLowersInvariantly(string? raw, string expected) =>
        Email.Normalize(raw).ShouldBe(expected);

    [Fact]
    public void Normalize_TurkishI_IsCultureInvariant()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");

            // Culture-sensitive lowering would give "alı@…" in tr-TR; the e-mail must not change.
            Email.Normalize("  ALI@BOREAS.TEST ").ShouldBe("ali@boreas.test");
            Email.Normalize("ali@boreas.test").ShouldBe(Email.Normalize("ALI@BOREAS.TEST"));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Normalize_DottedCapitalI_GivesTheSameResultInEveryCulture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            var invariant = Email.Normalize("ALİ@BOREAS.TEST");
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
            Email.Normalize("ALİ@BOREAS.TEST").ShouldBe(invariant);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>Spec 0008, AC-2: one @, something on both sides, no space or control character, at most 254.</summary>
    [Theory]
    [InlineData("yeni@boreas.test", true)]
    [InlineData("ad.soyad+is@alt.boreas.test", true)]
    [InlineData("a@b", true)]
    [InlineData("", false)]
    [InlineData("boreas.test", false)]
    [InlineData("@boreas.test", false)]
    [InlineData("yeni@", false)]
    [InlineData("a@b@c", false)]
    [InlineData("ye ni@boreas.test", false)]
    [InlineData("yeni@boreas\t.test", false)]
    [InlineData("yeni\0@boreas.test", false)]
    [InlineData("yeni\u00a0@boreas.test", false)]
    public void IsValid_ChecksTheShape(string email, bool valid) => Email.IsValid(email).ShouldBe(valid);

    [Theory]
    [InlineData(254, true)]
    [InlineData(255, false)]
    public void IsValid_AtMost254Characters(int length, bool valid) =>
        Email.IsValid(new string('a', length - "@b.test".Length) + "@b.test").ShouldBe(valid);
}
