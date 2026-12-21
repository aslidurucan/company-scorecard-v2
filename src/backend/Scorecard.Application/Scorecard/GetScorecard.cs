using Mediator;
using Scorecard.Application.Common;
using Scorecard.Application.Identity.Contracts;
using Scorecard.Domain.Common;
using Scorecard.Domain.Identity;

namespace Scorecard.Application.Scorecard;

/// <summary>The scorecard of the current period. No data exists yet, so it reports none.</summary>
[RequiresPermission(Permission.ScorecardRead)]
public sealed record GetScorecardQuery : IQuery<ScorecardDto>;

/// <param name="Period">The current calendar quarter, e.g. "2026 Q4".</param>
/// <param name="HasData">False while no targets, quotes, collections or expenses exist.</param>
/// <param name="OrganizationName">The session's organization (spec 0002, Req 9), never one the client names.</param>
public sealed record ScorecardDto(string Period, bool HasData, string OrganizationName);

public sealed class GetScorecardHandler(TimeProvider clock, ICurrentPrincipal principal, IOrganizationDirectory organizations)
    : IQueryHandler<GetScorecardQuery, ScorecardDto>
{
    /// <summary>Organization time zone default (docs/conventions.md, Data rules).</summary>
    public static readonly TimeZoneInfo DefaultZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");

    public async ValueTask<ScorecardDto> Handle(GetScorecardQuery query, CancellationToken cancellationToken)
    {
        var quarter = Quarter.From(clock.GetUtcNow(), DefaultZone);
        var organizationName = await organizations.GetNameAsync(principal.OrganizationId, cancellationToken) ?? string.Empty;
        return new ScorecardDto(quarter.Label, HasData: false, organizationName);
    }
}
