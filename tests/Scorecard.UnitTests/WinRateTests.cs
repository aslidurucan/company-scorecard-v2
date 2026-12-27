using Scorecard.Domain.Quotes;
using Shouldly;

namespace Scorecard.UnitTests;

/// <summary>Spec 0006, AC-13 (BR-5): whole percent, half up, by count and by amount apart.</summary>
public class WinRateTests
{
    [Theory]
    [InlineData(0, 0, null)]
    [InlineData(0, 3, 0)]
    [InlineData(3, 0, 100)]
    [InlineData(1, 1, 50)]
    [InlineData(1, 2, 33)]
    [InlineData(2, 1, 67)]
    [InlineData(1, 7, 13)] // 12.5
    [InlineData(5, 3, 63)] // 62.5: to even would be 62
    public void BR5_ByCount(int won, int lost, int? expected) =>
        WinRate.Of(new QuoteOutcomes(won, won, lost, lost)).ShouldBe(new WinRate(expected, expected));

    [Fact]
    public void BR5_ByAmount_IsItsOwnRate()
    {
        WinRate.Of(new QuoteOutcomes(1, 900m, 3, 100m)).ShouldBe(new WinRate(25, 90));
        WinRate.Of(new QuoteOutcomes(1, 0.01m, 1, 999_999_999.99m)).ShouldBe(new WinRate(50, 0));
        WinRate.Of(new QuoteOutcomes(1, 0.125m, 1, 0.875m)).ShouldBe(new WinRate(50, 13));
    }
}
