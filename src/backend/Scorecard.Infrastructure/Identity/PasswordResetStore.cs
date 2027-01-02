using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Common;
using Scorecard.Application.Identity;
using Scorecard.Domain.Identity;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.Identity;

/// <summary>
/// Pending password links (spec 0011, ADR-0007). The link names its user, so using it and the operator's command read across
/// organizations and write inside the system scope — here, in Tenancy &amp; Identity, and nowhere else. Row locks are raw
/// SQL: within an organization they name the organization themselves, besides the filter.
/// </summary>
public sealed class PasswordResetStore(ScorecardDbContext db, TenantSystemScope systemScope, ITenantContext tenant) : IPasswordResetStore
{
    public PasswordResetLink NewLink()
    {
        var token = SecretToken.New();
        return new PasswordResetLink(token, SecretToken.Hash(token));
    }

    public Task<PasswordReset?> FindAsync(Guid userId, CancellationToken cancellationToken) =>
        db.PasswordResets.AsNoTracking().SingleOrDefaultAsync(reset => reset.UserId == userId, cancellationToken);

    public async Task<PasswordReset?> LockAsync(Guid userId, CancellationToken cancellationToken) =>
        (await LockOfAsync(userId, issuedToo: false, cancellationToken)).SingleOrDefault();

    /// <summary>One that is replaced or used meanwhile is not in the list: the row is read again after the wait.</summary>
    public async Task<IReadOnlyList<PasswordReset>> LockOfAsync(Guid userId, bool issuedToo, CancellationToken cancellationToken) =>
        await db.PasswordResets
            .FromSql($"SELECT * FROM password_resets WHERE organization_id = {tenant.OrganizationId} AND (user_id = {userId} OR ({issuedToo} AND issued_by_user_id = {userId})) ORDER BY id FOR UPDATE")
            .ToListAsync(cancellationToken);

    public void Add(PasswordReset reset) => db.PasswordResets.Add(reset);

    public void Remove(PasswordReset reset) => db.PasswordResets.Remove(reset);

    public Task<PasswordReset?> FindByTokenAsync(string token, CancellationToken cancellationToken)
    {
        var hash = SecretToken.Hash(token);
        return db.PasswordResets.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(reset => reset.TokenHash == hash, cancellationToken);
    }

    public async Task<PasswordReset?> LockAcrossAsync(Guid userId, CancellationToken cancellationToken) =>
        (await db.PasswordResets.FromSql($"SELECT * FROM password_resets WHERE user_id = {userId} FOR UPDATE")
            .IgnoreQueryFilters().ToListAsync(cancellationToken)).SingleOrDefault();

    /// <summary>The scope is open for this one save only.</summary>
    public async Task SaveAcrossAsync(CancellationToken cancellationToken)
    {
        using (systemScope.Begin())
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
