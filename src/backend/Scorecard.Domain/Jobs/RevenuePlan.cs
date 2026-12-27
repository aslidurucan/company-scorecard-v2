using System.Globalization;
using Scorecard.Domain.Common;

namespace Scorecard.Domain.Jobs;

/// <summary>One month's planned amount.</summary>
public sealed record PlanLine(Period Period, decimal Amount);

/// <summary>The field names an error of the plan carries.</summary>
public static class PlanFields
{
    public const string Distribution = "distribution";
    public const string FirstMonth = "firstMonth";
    public const string Count = "count";
    public const string Lines = "lines";

    /// <param name="index">The row as entered, from 0.</param>
    public static string Month(int index) => string.Create(CultureInfo.InvariantCulture, $"lines.{index}.month");

    public static string Amount(int index) => string.Create(CultureInfo.InvariantCulture, $"lines.{index}.amount");
}

/// <summary>
/// The contract amount spread over months (spec 0006, Req 5; BR-9). Every line is at least 0,01. The lines of a single
/// or equal plan always add up to the contract; a manual one may not yet: <see cref="Difference"/> says by how much,
/// and <see cref="RefuseUnlessBalanced"/> keeps it from being saved.
/// </summary>
public sealed class RevenuePlan
{
    public const int MinInstallments = 2;
    public const int MaxLines = 60;

    /// <summary>The first month is this month to 24 months later.</summary>
    public const int LatestStart = 24;

    /// <summary>The last month is at most 59 months after the first.</summary>
    public const int LongestSpan = MaxLines - 1;

    private RevenuePlan(Distribution distribution, IReadOnlyList<PlanLine> lines, decimal contract)
    {
        Distribution = distribution;
        Lines = lines;
        Total = lines.Sum(line => line.Amount);
        Difference = Total - contract;
    }

    public Distribution Distribution { get; }

    /// <summary>In month order.</summary>
    public IReadOnlyList<PlanLine> Lines { get; }

    public decimal Total { get; }

    /// <summary>Total less contract: below zero is short, above is over.</summary>
    public decimal Difference { get; }

    public static Result<RevenuePlan> Single(string? firstMonth, Money contract, Period thisMonth)
    {
        var errors = new FieldErrors();
        return ReadFirstMonth(firstMonth, thisMonth, errors) is { } month
            ? new RevenuePlan(Distribution.TekSeferlik, [new PlanLine(month, contract.Amount)], contract.Amount)
            : errors.ToError();
    }

    /// <summary>Each installment is the amount ÷ count to the nearest kuruş, half up; the last one takes the difference.</summary>
    public static Result<RevenuePlan> Equal(string? firstMonth, string? count, Money contract, Period thisMonth)
    {
        var errors = new FieldErrors();
        var first = ReadFirstMonth(firstMonth, thisMonth, errors);
        if (ReadCount(count, errors) is not { } installments || first is not { } month)
        {
            return errors.ToError();
        }

        var each = decimal.Round(contract.Amount / installments, 2, MidpointRounding.AwayFromZero);
        var last = contract.Amount - (each * (installments - 1));
        if (each < AmountText.Minimum || last < AmountText.Minimum)
        {
            errors.Add(PlanFields.Count, FieldReason.TooSmall);
            return errors.ToError();
        }

        return new RevenuePlan(
            Distribution.EsitTaksit,
            [.. Enumerable.Range(0, installments).Select(i => new PlanLine(month.AddMonths(i), i == installments - 1 ? last : each))],
            contract.Amount);
    }

    /// <summary>The user's own rows, in any order; every refused cell is named by its row.</summary>
    public static Result<RevenuePlan> Manual(IReadOnlyList<(string? Month, string? Amount)>? rows, Money contract, Period thisMonth)
    {
        var errors = new FieldErrors();
        if (rows is null || rows.Count is 0 or > MaxLines)
        {
            errors.Add(PlanFields.Lines, rows is { Count: > MaxLines } ? FieldReason.TooMany : FieldReason.Required);
            return errors.ToError();
        }

        var months = rows.Select((row, i) => ReadMonth(PlanFields.Month(i), row.Month, thisMonth, errors)).ToList();
        var amounts = rows.Select((row, i) => AmountText.Read(PlanFields.Amount(i), row.Amount, errors)).ToList();
        CheckSpan(months, thisMonth, errors);
        return errors.Any
            ? errors.ToError()
            : new RevenuePlan(
                Distribution.Elle,
                [.. months.Zip(amounts, (month, amount) => new PlanLine(month!.Value, amount!.Value.Amount)).OrderBy(line => line.Period)],
                contract.Amount);
    }

    /// <summary>BR-9: a plan that does not add up to the contract is never saved.</summary>
    public Error? RefuseUnlessBalanced()
    {
        if (Difference == 0m)
        {
            return null;
        }

        var errors = new FieldErrors();
        errors.Add(PlanFields.Lines, Difference < 0m ? FieldReason.Short : FieldReason.Over);
        return errors.ToError();
    }

    private static Period? ReadFirstMonth(string? text, Period thisMonth, FieldErrors errors)
    {
        var month = ReadMonth(PlanFields.FirstMonth, text, thisMonth, errors);
        if (month is { } first && first.MonthsSince(thisMonth) > LatestStart)
        {
            errors.Add(PlanFields.FirstMonth, FieldReason.OutOfRange);
            return null;
        }

        return month;
    }

    private static Period? ReadMonth(string field, string? text, Period thisMonth, FieldErrors errors)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            errors.Add(field, FieldReason.Required);
        }
        else if (!Period.TryParse(text, out var month))
        {
            errors.Add(field, FieldReason.Invalid);
        }
        else if (month < thisMonth)
        {
            errors.Add(field, FieldReason.Past);
        }
        else
        {
            return month;
        }

        return null;
    }

    private static int? ReadCount(string? text, FieldErrors errors)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            errors.Add(PlanFields.Count, FieldReason.Required);
        }
        else if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var count))
        {
            errors.Add(PlanFields.Count, FieldReason.Invalid);
        }
        else if (count is < MinInstallments or > MaxLines)
        {
            errors.Add(PlanFields.Count, FieldReason.OutOfRange);
        }
        else
        {
            return count;
        }

        return null;
    }

    /// <summary>A month once only; the earliest one starts in time and the others follow within the span.</summary>
    private static void CheckSpan(List<Period?> months, Period thisMonth, FieldErrors errors)
    {
        var first = months.Min();
        var seen = new HashSet<Period>();
        for (var i = 0; i < months.Count; i++)
        {
            if (months[i] is not { } month)
            {
                continue;
            }

            if (!seen.Add(month))
            {
                errors.Add(PlanFields.Month(i), FieldReason.Duplicate);
            }
            else if (month.MonthsSince(first!.Value) > LongestSpan || (month == first && month.MonthsSince(thisMonth) > LatestStart))
            {
                errors.Add(PlanFields.Month(i), FieldReason.OutOfRange);
            }
        }
    }
}
