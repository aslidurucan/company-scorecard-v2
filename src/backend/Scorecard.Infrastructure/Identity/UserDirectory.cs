using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Identity;
using Scorecard.Domain.Identity;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.Identity;

/// <summary>
/// Sign-in, accepting an invitation and opening an organization look users up by e-mail, and refresh by id, across
/// organizations, with no session yet:
/// docs/architecture.md (FD-6) allows IgnoreQueryFilters here, in Tenancy &amp; Identity, and nowhere else.
/// Every other lookup goes through the organization filter (spec 0003, Req 1).
/// </summary>
public sealed class UserDirectory(ScorecardDbContext db) : IUserDirectory
{
    public Task<User?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        db.Users.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(user => user.Email == normalizedEmail, cancellationToken);

    public Task<User?> FindByIdAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Users.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(user => user.Id == userId, cancellationToken);

    public async Task<IReadOnlyList<User>> ListAsync(CancellationToken cancellationToken) =>
        await db.Users.AsNoTracking().ToListAsync(cancellationToken);

    public Task<User?> FindAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Users.AsNoTracking().SingleOrDefaultAsync(user => user.Id == userId, cancellationToken);
}
