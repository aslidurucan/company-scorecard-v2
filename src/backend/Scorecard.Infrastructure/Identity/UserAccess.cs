using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Common;
using Scorecard.Application.Identity;
using Scorecard.Domain.Identity;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.Identity;

/// <summary>
/// Row locks on users (spec 0009, ADR-0006). Raw SQL, so Tenancy &amp; Identity only; within an organization it names the
/// organization itself, besides the filter: another organization's row is never locked, let alone returned.
/// After a wait PostgreSQL gives the row as it was committed, not as it was when the wait began.
/// </summary>
public sealed class UserAccess(ScorecardDbContext db, ITenantContext tenant) : IUserAccess
{
    public async Task<User?> HoldForSignInAsync(Guid userId, CancellationToken cancellationToken) =>
        (await db.Users.FromSql($"SELECT * FROM users WHERE id = {userId} FOR SHARE")
            .IgnoreQueryFilters().AsNoTracking().ToListAsync(cancellationToken)).SingleOrDefault();

    public async Task<User?> HoldAsync(Guid userId, CancellationToken cancellationToken) =>
        (await db.Users.FromSql($"SELECT * FROM users WHERE id = {userId} AND organization_id = {tenant.OrganizationId} FOR SHARE")
            .AsNoTracking().ToListAsync(cancellationToken)).SingleOrDefault();

    public async Task<LockedUsers> LockAsync(Guid actorId, Guid? targetId, CancellationToken cancellationToken)
    {
        Guid[] ids = [actorId, targetId ?? actorId];
        var users = await db.Users
            .FromSql($"SELECT * FROM users WHERE id = ANY({ids}) AND organization_id = {tenant.OrganizationId} ORDER BY id FOR NO KEY UPDATE")
            .ToListAsync(cancellationToken);
        return new LockedUsers(
            users.SingleOrDefault(user => user.Id == actorId),
            targetId is { } id ? users.SingleOrDefault(user => user.Id == id) : null);
    }

    public async Task<User?> LockAcrossAsync(Guid userId, CancellationToken cancellationToken) =>
        (await db.Users.FromSql($"SELECT * FROM users WHERE id = {userId} FOR NO KEY UPDATE")
            .IgnoreQueryFilters().ToListAsync(cancellationToken)).SingleOrDefault();

    public async Task<IReadOnlyList<User>> LockOwnersAcrossAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var owner = Role.Sahip.Code();
        return await db.Users
            .FromSql($"SELECT * FROM users WHERE organization_id = {organizationId} AND role = {owner} ORDER BY id FOR NO KEY UPDATE")
            .IgnoreQueryFilters().ToListAsync(cancellationToken);
    }
}
