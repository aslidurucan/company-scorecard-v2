using System.Globalization;
using Scorecard.Domain.Common;
using Scorecard.Domain.Quotes;
using Shouldly;

namespace Scorecard.UnitTests;

/// <summary>Spec 0004, AC-2: the amount's limits, on the API's text.</summary>
public class QuoteAmountTests
{
    [Theory]
    [InlineData("0.01", "0.01")]
    [InlineData("1250.50", "1250.50")]
    [InlineData("395000", "395000.00")]
    [InlineData("999999999.99", "999999999.99")]
    public void Read_WithinLimits_IsExact(string text, string expected)
    {
        var errors = new FieldErrors();

        var amount = QuoteAmount.Read("amount", text, errors);

        errors.Any.ShouldBeFalse();
        amount!.Value.ToApiText().ShouldBe(expected);
        amount.Value.Currency.ShouldBe("TRY");
    }

    [Theory]
    [InlineData(null, FieldReason.Required)]
    [InlineData("  ", FieldReason.Required)]
    [InlineData("0", FieldReason.OutOfRange)]
    [InlineData("-5", FieldReason.OutOfRange)]
    [InlineData("1000000000", FieldReason.OutOfRange)]
    [InlineData("0.001", FieldReason.Invalid)]
    [InlineData("1250.505", FieldReason.Invalid)]
    [InlineData("1.250.000", FieldReason.Invalid)]
    [InlineData("1250,50", FieldReason.Invalid)]
    [InlineData("1,250.50", FieldReason.Invalid)]
    [InlineData("1e3", FieldReason.Invalid)]
    [InlineData("abc", FieldReason.Invalid)]
    [InlineData("0000000000000000000000000000000001", FieldReason.Invalid)]
    public void Read_OutsideTheRules_IsRefused(string? text, string reason)
    {
        var errors = new FieldErrors();

        QuoteAmount.Read("amount", text, errors).ShouldBeNull();

        errors.ToError().Fields["amount"].ShouldBe(reason);
    }

    /// <summary>The server runs in tr-TR, where "." groups thousands: neither reading nor writing may follow it.</summary>
    [Fact]
    public void ReadAndWrite_DoNotFollowTheThreadsCulture()
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
        try
        {
            QuoteAmount.Read("amount", "1250.50", new FieldErrors())!.Value.ToApiText().ShouldBe("1250.50");
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}
