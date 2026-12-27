using Scorecard.Domain.Common;
using Scorecard.Domain.Jobs;
using Shouldly;

namespace Scorecard.UnitTests;

/// <summary>Spec 0006, AC-3 and AC-9: what a job takes from its quote, and its number.</summary>
public class JobTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly WonContract Contract = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Pompa bakımı", Money.Lira(100m));

    [Theory]
    [InlineData(1, "İŞ-001")]
    [InlineData(999, "İŞ-999")]
    [InlineData(1000, "İŞ-1000")]
    public void Number_HasThreeDigitsThenFour(int sequence, string expected) => Job.NumberOf(sequence).ShouldBe(expected);

    [Fact]
    public void Open_TakesTheContract_AndStartsWaiting()
    {
        var plan = new PlanLine[] { new(new Period(2026, 12), 60m), new(new Period(2027, 1), 40m) };

        var (job, lines) = Job.Open(Contract, 7, Distribution.EsitTaksit, plan, Now);

        (job.OrganizationId, job.QuoteId, job.CustomerId, job.OwnerId, job.Title, job.ContractAmount, job.OpenedAt)
            .ShouldBe((Contract.OrganizationId, Contract.QuoteId, Contract.CustomerId, Contract.OwnerId, Contract.Title, Contract.Amount, Now));
        (job.Number, job.Status, job.Distribution, job.Id.Version).ShouldBe(("İŞ-007", JobStatus.Aktif, Distribution.EsitTaksit, 7));
        lines.Select(line => new PlanLine(line.Period, line.AmountValue)).ShouldBe(plan);
        lines.ShouldAllBe(line => line.JobId == job.Id && line.OrganizationId == job.OrganizationId && line.Status == RevenueLineStatus.Bekliyor);
    }

    [Theory]
    [InlineData(new double[0])]
    [InlineData(new[] { 99.99 })]
    [InlineData(new[] { 100.01 })]
    [InlineData(new double[] { 100, 0 })]
    [InlineData(new double[] { 101, -1 })]
    public void BR9_LinesThatDoNotAddUp_NeverMakeAJob(double[] amounts)
    {
        var plan = amounts.Select((amount, i) => new PlanLine(new Period(2027, i + 1), (decimal)amount)).ToList();

        Should.Throw<InvalidOperationException>(() => Job.Open(Contract, 1, Distribution.Elle, plan, Now));
    }

    [Fact]
    public void Codes_RoundTrip()
    {
        foreach (var distribution in Enum.GetValues<Distribution>())
        {
            JobCodes.TryParse(distribution.Code(), out Distribution read).ShouldBeTrue();
            read.ShouldBe(distribution);
        }

        JobCodes.TryParse("AKTIF", out JobStatus _).ShouldBeTrue();
        JobCodes.TryParse("BEKLIYOR", out RevenueLineStatus _).ShouldBeTrue();
        JobCodes.TryParse("elle", out Distribution _).ShouldBeFalse();
    }
}
