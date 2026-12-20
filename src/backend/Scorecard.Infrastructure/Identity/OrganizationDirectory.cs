using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Identity.Contracts;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.Identity;

public sealed class OrganizationDirectory(ScorecardDbContext db) : IOrganizationDirectory
{
    public Task<string?> GetNameAsync(Guid organizationId, CancellationToken cancellationToken) =>
        db.Organizations.AsNoTracking()
            .Where(organization => organization.Id == organizationId)
            .Select(organization => organization.Name)
            .SingleOrDefaultAsync(cancellationToken);
}
