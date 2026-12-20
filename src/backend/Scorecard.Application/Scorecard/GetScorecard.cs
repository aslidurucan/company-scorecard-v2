using Mediator;
using Scorecard.Domain.Common;

namespace Scorecard.Application.Scorecard;

/// <summary>The scorecard of the current period. Spec 0001: no data exists yet, so it reports none.</summary>
public sealed record GetScorecardQuery : IQuery<ScorecardDto>;

/// <param name="Period">The current calendar quarter, e.g. "2026 Q4".</param>
/// <param name="HasData">False while no targets, quotes, collections or expenses exist.</param>
public sealed record ScorecardDto(string Period, bool HasData);

public sealed class GetScorecardHandler(TimeProvider clock) : IQueryHandler<GetScorecardQuery, ScorecardDto>
{
    /// <summary>Organization time zone default (docs/conventions.md, Data rules).</summary>
    public static readonly TimeZoneInfo DefaultZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");

    public ValueTask<ScorecardDto> Handle(GetScorecardQuery query, CancellationToken cancellationToken)
    {
        var quarter = Quarter.From(clock.GetUtcNow(), DefaultZone);
        return ValueTask.FromResult(new ScorecardDto(quarter.Label, HasData: false));
    }
}
