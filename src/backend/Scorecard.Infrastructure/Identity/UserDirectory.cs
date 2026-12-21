using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Identity;
using Scorecard.Domain.Identity;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.Identity;

/// <summary>
/// Sign-in looks users up by e-mail across organizations; docs/architecture.md allows it here, in
/// Tenancy &amp; Identity, and nowhere else.
/// </summary>
public sealed class UserDirectory(ScorecardDbContext db) : IUserDirectory
{
    public Task<User?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        db.Users.AsNoTracking().SingleOrDefaultAsync(user => user.Email == normalizedEmail, cancellationToken);

    public Task<User?> FindByIdAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Users.AsNoTracking().SingleOrDefaultAsync(user => user.Id == userId, cancellationToken);
}
