using Scorecard.Domain.Common;

namespace Scorecard.Application.Jobs.Contracts;

/// <summary>What the distribution form sends, as text: the server reads and refuses each field itself (spec 0006, Req 5).</summary>
/// <param name="Distribution">TEK_SEFERLIK, ESIT_TAKSIT or ELLE; it decides which of the other fields are read.</param>
public sealed record PlanInput(string? Distribution, string? FirstMonth, string? Count, IReadOnlyList<PlanRow?>? Lines);

public sealed record PlanRow(string? Month, string? Amount);

/// <summary>A revenue plan as another module sees it.</summary>
/// <param name="Lines">In month order; each amount at least 0,01.</param>
/// <param name="Difference">Total less contract amount; not zero only for a manual plan that cannot be saved yet.</param>
public sealed record PlannedRevenue(string Distribution, IReadOnlyList<PlannedMonth> Lines, decimal Total, decimal Difference);

public sealed record PlannedMonth(Period Period, decimal Amount);

/// <summary>
/// Jobs &amp; Revenue's public contract (FD-3): the one place a contract amount is spread over months, so what is shown
/// before saving is what is saved (AC-8).
/// </summary>
public interface IRevenuePlanner
{
    /// <summary>The plan, or its refused fields. A manual plan that does not add up is still returned.</summary>
    Result<PlannedRevenue> Plan(PlanInput input, Money contractAmount);

    /// <summary>The plan to save: one that does not add up is refused too (BR-9).</summary>
    Result<PlannedRevenue> PlanToSave(PlanInput input, Money contractAmount);
}
