using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Identity.Contracts;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.Identity;

/// <summary>At most 10 users per organization (docs/domain.md); the organization filter does the rest.</summary>
public sealed class OrganizationMembers(ScorecardDbContext db) : IOrganizationMembers
{
    public async Task<IReadOnlyList<OrganizationMember>> ListAsync(CancellationToken cancellationToken) =>
        await db.Users.AsNoTracking()
            .OrderBy(user => user.DisplayName)
            .Select(user => new OrganizationMember(user.Id, user.DisplayName, user.Role, user.DisabledAt == null))
            .ToListAsync(cancellationToken);
}
