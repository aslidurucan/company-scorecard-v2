using Scorecard.Application.Common;
using Scorecard.Application.Jobs.Contracts;
using Scorecard.Domain.Common;
using Scorecard.Domain.Jobs;

namespace Scorecard.Application.Jobs;

/// <summary>BR-9 for the months of the organization's calendar (spec 0006, Req 5 and 10).</summary>
public sealed class RevenuePlanner(OrganizationCalendar calendar) : IRevenuePlanner
{
    public Result<PlannedRevenue> Plan(PlanInput input, Money contractAmount) => Read(input, contractAmount, toSave: false);

    public Result<PlannedRevenue> PlanToSave(PlanInput input, Money contractAmount) => Read(input, contractAmount, toSave: true);

    private Result<PlannedRevenue> Read(PlanInput input, Money contractAmount, bool toSave)
    {
        if (!JobCodes.TryParse(input.Distribution, out Distribution distribution))
        {
            var errors = new FieldErrors();
            errors.Add(PlanFields.Distribution, string.IsNullOrWhiteSpace(input.Distribution) ? FieldReason.Required : FieldReason.Invalid);
            return errors.ToError();
        }

        var thisMonth = calendar.ThisMonth;
        var read = distribution switch
        {
            Distribution.TekSeferlik => RevenuePlan.Single(input.FirstMonth, contractAmount, thisMonth),
            Distribution.EsitTaksit => RevenuePlan.Equal(input.FirstMonth, input.Count, contractAmount, thisMonth),
            _ => RevenuePlan.Manual([.. (input.Lines ?? []).Select(row => (row?.Month, row?.Amount))], contractAmount, thisMonth),
        };
        if ((read.Error ?? (toSave ? read.Value.RefuseUnlessBalanced() : null)) is { } refused)
        {
            return refused;
        }

        var plan = read.Value;
        return new PlannedRevenue(
            distribution.Code(), [.. plan.Lines.Select(line => new PlannedMonth(line.Period, line.Amount))], plan.Total, plan.Difference);
    }
}
