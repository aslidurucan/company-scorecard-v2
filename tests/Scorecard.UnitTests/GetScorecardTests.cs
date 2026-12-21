using Microsoft.Extensions.Time.Testing;
using Scorecard.Application.Common;
using Scorecard.Application.Identity.Contracts;
using Scorecard.Application.Scorecard;
using Scorecard.Domain.Identity;
using Shouldly;

namespace Scorecard.UnitTests;

public class GetScorecardTests
{
    private static readonly Guid Boreas = Guid.NewGuid();

    private static GetScorecardHandler Handler(DateTimeOffset now) =>
        new(new FakeTimeProvider(now), new FakePrincipal(Boreas), new FakeOrganizations());

    [Fact]
    public async Task Handle_NoData_ReturnsHasDataFalse()
    {
        var result = await Handler(new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero))
            .Handle(new GetScorecardQuery(), TestContext.Current.CancellationToken);
        result.HasData.ShouldBeFalse();
    }

    [Fact]
    public async Task Handle_ReturnsCurrentQuarterInOrganizationZone()
    {
        var result = await Handler(new DateTimeOffset(2026, 12, 31, 21, 30, 0, TimeSpan.Zero))
            .Handle(new GetScorecardQuery(), TestContext.Current.CancellationToken);
        result.Period.ShouldBe("2027 Q1");
    }

    /// <summary>Spec 0002, Req 9: the organization comes from the verified session.</summary>
    [Fact]
    public async Task Handle_ReturnsTheSessionsOrganization()
    {
        var result = await Handler(new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero))
            .Handle(new GetScorecardQuery(), TestContext.Current.CancellationToken);
        result.OrganizationName.ShouldBe("Boreas Mühendislik");
    }

    private sealed class FakePrincipal(Guid organizationId) : ICurrentPrincipal
    {
        public Guid UserId { get; } = Guid.NewGuid();

        public Guid OrganizationId { get; } = organizationId;

        public Role Role => Role.Goruntuleyici;

        public Guid SessionId { get; } = Guid.NewGuid();
    }

    private sealed class FakeOrganizations : IOrganizationDirectory
    {
        public Task<string?> GetNameAsync(Guid organizationId, CancellationToken cancellationToken) =>
            Task.FromResult(organizationId == Boreas ? "Boreas Mühendislik" : null);
    }
}
