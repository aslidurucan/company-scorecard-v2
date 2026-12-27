using Scorecard.Domain.Common;
using Scorecard.Domain.Jobs;
using Shouldly;

namespace Scorecard.UnitTests;

/// <summary>Spec 0006, AC-5, AC-6 and AC-7: BR-9 on the plan itself.</summary>
public class RevenuePlanTests
{
    private static readonly Period ThisMonth = new(2026, 12);

    [Fact]
    public void BR9_480000In7_IsTheSpecsExample()
    {
        var plan = Equal(480_000m, "7");

        plan.Lines.Select(line => line.Amount).ShouldBe([68_571.43m, 68_571.43m, 68_571.43m, 68_571.43m, 68_571.43m, 68_571.43m, 68_571.42m]);
        plan.Lines.Select(line => line.Period.ToString()).ShouldBe(["2026-12", "2027-01", "2027-02", "2027-03", "2027-04", "2027-05", "2027-06"]);
        (plan.Total, plan.Difference).ShouldBe((480_000m, 0m));
    }

    /// <summary>100,01 ÷ 2 = 50,005: half a kuruş goes up, so the last one is the smaller.</summary>
    [Fact]
    public void BR9_HalfAKurus_GoesUp() =>
        Equal(100.01m, "2").Lines.Select(line => line.Amount).ShouldBe([50.01m, 50.00m]);

    [Theory]
    [InlineData("2", null)]
    [InlineData("60", null)]
    [InlineData("1", FieldReason.OutOfRange)]
    [InlineData("61", FieldReason.OutOfRange)]
    [InlineData("", FieldReason.Required)]
    [InlineData("iki", FieldReason.Invalid)]
    [InlineData("-2", FieldReason.Invalid)]
    [InlineData("2.5", FieldReason.Invalid)]
    [InlineData("99999999999", FieldReason.Invalid)]
    public void Equal_Count_IsTwoToSixty(string count, string? reason)
    {
        var result = RevenuePlan.Equal("2026-12", count, Money.Lira(480_000m), ThisMonth);

        (result.Error?.Fields["count"]).ShouldBe(reason);
    }

    /// <summary>A fixed seed: the same amounts on every run, over the whole range, for every count.</summary>
    [Fact]
    public void BR9_AnyAmountAnyCount_AddsUpOrIsRefused()
    {
        var random = new Random(20261227);
        var amounts = new[] { 0.01m, 0.02m, 0.59m, 0.60m, 0.61m, 0.89m, 0.90m, 1m, 999_999_999.99m }
            .Concat(Enumerable.Range(0, 300).Select(i => random.NextInt64(1, (long)Math.Pow(10, 2 + (i % 10)) - 1) / 100m))
            .ToList();
        var refused = 0;
        foreach (var amount in amounts)
        {
            for (var count = 2; count <= 60; count++)
            {
                var result = RevenuePlan.Equal("2026-12", $"{count}", Money.Lira(amount), ThisMonth);
                if (!result.IsSuccess)
                {
                    refused++;
                    result.Error!.Fields.ShouldBe(new Dictionary<string, string> { ["count"] = FieldReason.TooSmall });
                    amount.ShouldBeLessThan(count * ((0.005m * (count - 1)) + 0.01m)); // rounding up can cost the last one half a kuruş per installment
                    continue;
                }

                var lines = result.Value.Lines;
                lines.Count.ShouldBe(count);
                lines.Sum(line => line.Amount).ShouldBe(amount);
                lines.ShouldAllBe(line => line.Amount >= 0.01m && decimal.Round(line.Amount, 2) == line.Amount);
            }
        }

        refused.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void Single_PutsAllInTheMonth()
    {
        var plan = RevenuePlan.Single("2027-02", Money.Lira(1250.50m), ThisMonth).Value;

        plan.Lines.ShouldBe([new PlanLine(new Period(2027, 2), 1250.50m)]);
        plan.RefuseUnlessBalanced().ShouldBeNull();
    }

    [Theory]
    [InlineData("2026-11", FieldReason.Past)]
    [InlineData("0001-01", FieldReason.Past)]
    [InlineData("2026-12", null)]
    [InlineData("2028-12", null)] // 24 months later
    [InlineData("2029-01", FieldReason.OutOfRange)]
    [InlineData("9999-12", FieldReason.OutOfRange)]
    [InlineData(null, FieldReason.Required)]
    [InlineData("2026-13", FieldReason.Invalid)]
    public void FirstMonth_IsThisMonthToTwoYearsLater(string? month, string? reason)
    {
        foreach (var result in new[]
                 {
                     RevenuePlan.Single(month, Money.Lira(100m), ThisMonth),
                     RevenuePlan.Equal(month, "60", Money.Lira(100m), ThisMonth),
                 })
        {
            (result.Error?.Fields["firstMonth"]).ShouldBe(reason);
        }

        (RevenuePlan.Manual([(month, "100")], Money.Lira(100m), ThisMonth).Error?.Fields["lines.0.month"]).ShouldBe(reason);
    }

    [Fact]
    public void Manual_SkippingMonths_IsAcceptedInMonthOrder()
    {
        var plan = Manual(100m, ("2027-05", "60"), ("2026-12", "39.99"), ("2031-11", "0.01")).Value; // 59 months after the first

        plan.Lines.Select(line => $"{line.Period} {line.Amount}").ShouldBe(["2026-12 39.99", "2027-05 60", "2031-11 0.01"]);
        plan.RefuseUnlessBalanced().ShouldBeNull();
    }

    [Theory]
    [InlineData("99.99", "-0.01", FieldReason.Short)]
    [InlineData("100.01", "0.01", FieldReason.Over)]
    public void Manual_OneKurusOff_IsShownButNotSaved(string amount, string difference, string reason)
    {
        var plan = Manual(100m, ("2026-12", amount)).Value;

        plan.Difference.ShouldBe(decimal.Parse(difference, System.Globalization.CultureInfo.InvariantCulture));
        plan.RefuseUnlessBalanced()!.Fields.ShouldBe(new Dictionary<string, string> { ["lines"] = reason });
    }

    [Fact]
    public void Manual_EveryBadCell_IsNamedByItsRow()
    {
        var result = Manual(
            100m,
            ("2027-01", "0"), ("2026-12", "-1"), ("2027-01", "1.250.50"), ("2032-01", "1250.505"), (null, null), ("ocak", "1000000000"), ("2026-11", "1"), ("9999-12", "1"));

        result.Error!.Fields.ShouldBe(
            new Dictionary<string, string>
            {
                ["lines.0.amount"] = FieldReason.OutOfRange,
                ["lines.1.amount"] = FieldReason.OutOfRange,
                ["lines.2.month"] = FieldReason.Duplicate,
                ["lines.2.amount"] = FieldReason.Invalid,
                ["lines.3.month"] = FieldReason.OutOfRange, // 61 months after the first
                ["lines.3.amount"] = FieldReason.Invalid,
                ["lines.4.month"] = FieldReason.Required,
                ["lines.4.amount"] = FieldReason.Required,
                ["lines.5.month"] = FieldReason.Invalid,
                ["lines.5.amount"] = FieldReason.OutOfRange,
                ["lines.6.month"] = FieldReason.Past,
                ["lines.7.month"] = FieldReason.OutOfRange,
            },
            ignoreOrder: true);
    }

    /// <summary>The first month may be as late as 24 months from now, and the last 59 months after it.</summary>
    [Theory]
    [InlineData("2028-12", "2033-11", null)]
    [InlineData("2028-12", "2033-12", FieldReason.OutOfRange)]
    public void Manual_Span_IsFiftyNineMonths(string first, string last, string? reason) =>
        (Manual(2m, (first, "1"), (last, "1")).Error?.Fields["lines.1.month"]).ShouldBe(reason);

    [Fact]
    public void Manual_NoRowsOrSixtyOne_IsRefused()
    {
        RevenuePlan.Manual(null, Money.Lira(1m), ThisMonth).Error!.Fields["lines"].ShouldBe(FieldReason.Required);
        Manual(1m).Error!.Fields["lines"].ShouldBe(FieldReason.Required);
        Manual(61m, Rows(61)).Error!.Fields["lines"].ShouldBe(FieldReason.TooMany);
        Manual(60m, Rows(60)).IsSuccess.ShouldBeTrue();
    }

    private static (string?, string?)[] Rows(int count) =>
        [.. Enumerable.Range(0, count).Select(i => ((string?)ThisMonth.AddMonths(i).ToString(), (string?)"1"))];

    private static RevenuePlan Equal(decimal amount, string count) => RevenuePlan.Equal("2026-12", count, Money.Lira(amount), ThisMonth).Value;

    private static Result<RevenuePlan> Manual(decimal contract, params (string?, string?)[] rows) =>
        RevenuePlan.Manual(rows, Money.Lira(contract), ThisMonth);
}
