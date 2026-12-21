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
}
