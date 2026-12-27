using Mediator;
using Scorecard.Application.Common;
using Scorecard.Application.Jobs.Contracts;
using Scorecard.Domain.Common;
using Scorecard.Domain.Identity;

namespace Scorecard.Application.Quotes;

/// <summary>
/// The revenue plan a win would save (spec 0006, Req 4), for the version the user is looking at. Asks for what winning
/// asks for, since it shows the amount; it writes nothing.
/// </summary>
[RequiresPermission(Permission.QuotesWrite)]
public sealed record PreviewWinQuery(string Id, int? Version, PlanInput Plan) : IQuery<Result<PlanPreviewDto>>, ITargetsRecord
{
    public string? RecordId => Id;
}

/// <param name="Difference">How far the total is from the contract amount, without a sign: "0.00" when it matches.</param>
/// <param name="Direction">"short" or "over"; null when the plan can be saved.</param>
public sealed record PlanPreviewDto(string Distribution, IReadOnlyList<PlanLineDto> Lines, string Total, string Difference, string? Direction);

/// <param name="Period">"2026-12".</param>
public sealed record PlanLineDto(string Period, string Amount);

/// <summary>Answers in the order of <see cref="WinQuoteHandler"/>, with the same planner.</summary>
public sealed class PreviewWinHandler(ICurrentPrincipal principal, IQuoteStore quotes, IRevenuePlanner planner)
    : IQueryHandler<PreviewWinQuery, Result<PlanPreviewDto>>
{
    public async ValueTask<Result<PlanPreviewDto>> Handle(PreviewWinQuery query, CancellationToken cancellationToken)
    {
        var (quote, revision) = await quotes.RequireAsync(query.Id, QuoteAccess.For(principal), cancellationToken);
        if (quote.Version != query.Version)
        {
            return Error.Conflict;
        }

        if (!quote.CanWin)
        {
            return Error.InvalidState;
        }

        var planned = planner.Plan(query.Plan, revision.Amount);
        if (!planned.IsSuccess)
        {
            return planned.Error!;
        }

        var plan = planned.Value;
        return new PlanPreviewDto(
            plan.Distribution,
            [.. plan.Lines.Select(line => new PlanLineDto(line.Period.ToString(), Money.Lira(line.Amount).ToApiText()))],
            Money.Lira(plan.Total).ToApiText(),
            Money.Lira(Math.Abs(plan.Difference)).ToApiText(),
            plan.Difference switch { < 0m => FieldReason.Short, > 0m => FieldReason.Over, _ => null });
    }
}
