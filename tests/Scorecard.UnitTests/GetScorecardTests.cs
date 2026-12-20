using Microsoft.Extensions.Time.Testing;
using Scorecard.Application.Scorecard;
using Shouldly;

namespace Scorecard.UnitTests;

public class GetScorecardTests
{
    [Fact]
    public async Task Handle_NoData_ReturnsHasDataFalse()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero));
        var result = await new GetScorecardHandler(clock).Handle(new GetScorecardQuery(), TestContext.Current.CancellationToken);
        result.HasData.ShouldBeFalse();
    }

    [Fact]
    public async Task Handle_ReturnsCurrentQuarterInOrganizationZone()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 31, 21, 30, 0, TimeSpan.Zero));
        var result = await new GetScorecardHandler(clock).Handle(new GetScorecardQuery(), TestContext.Current.CancellationToken);
        result.Period.ShouldBe("2027 Q1");
    }
}
