using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Common;
using Scorecard.Application.Identity;
using Scorecard.Domain.Identity;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.Identity;

/// <summary>
/// Pending invitations (spec 0008, ADR-0005). The link names its organization, so the anonymous side and the operator's
/// command read across organizations and write inside the system scope — here, in Tenancy &amp; Identity, and nowhere else.
/// </summary>
public sealed class InvitationStore(ScorecardDbContext db, TenantSystemScope systemScope, ITenantContext tenant) : IInvitationStore
{
    public InvitationLink NewLink()
    {
        var token = SecretToken.New();
        return new InvitationLink(token, SecretToken.Hash(token));
    }

    public async Task<IReadOnlyList<Invitation>> ListAsync(CancellationToken cancellationToken) =>
        await db.Invitations.AsNoTracking().ToListAsync(cancellationToken);

    public Task<Invitation?> FindAsync(Guid invitationId, CancellationToken cancellationToken) =>
        db.Invitations.SingleOrDefaultAsync(invitation => invitation.Id == invitationId, cancellationToken);

    public Task<bool> IsInvitedAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        db.Invitations.AnyAsync(invitation => invitation.Email == normalizedEmail, cancellationToken);

    public Task<bool> IsMemberAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        db.Users.AnyAsync(user => user.Email == normalizedEmail, cancellationToken);

    /// <summary>A renewal by another owner that commits meanwhile takes its invitation out of this list: the row is read again after the wait.</summary>
    public async Task<IReadOnlyList<Invitation>> LockIssuedByAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.Invitations
            .FromSql($"SELECT * FROM invitations WHERE organization_id = {tenant.OrganizationId} AND issued_by_user_id = {userId} ORDER BY id FOR UPDATE")
            .ToListAsync(cancellationToken);

    public void Add(Invitation invitation) => db.Invitations.Add(invitation);

    public void Remove(Invitation invitation) => db.Invitations.Remove(invitation);

    public Task<Invitation?> FindByTokenAsync(string token, CancellationToken cancellationToken)
    {
        var hash = SecretToken.Hash(token);
        return db.Invitations.IgnoreQueryFilters().SingleOrDefaultAsync(invitation => invitation.TokenHash == hash, cancellationToken);
    }

    public Task AcceptAsync(Invitation invitation, User user, CancellationToken cancellationToken)
    {
        db.Invitations.Remove(invitation);
        db.Users.Add(user);
        return SaveInSystemScopeAsync(cancellationToken);
    }

    public Task<bool> OrganizationNameExistsAsync(string name, CancellationToken cancellationToken) =>
        db.Organizations.AnyAsync(organization => organization.Name == name, cancellationToken);

    public Task OpenAsync(Organization organization, Invitation firstOwner, CancellationToken cancellationToken)
    {
        db.Organizations.Add(organization);
        db.Invitations.Add(firstOwner);
        return SaveInSystemScopeAsync(cancellationToken);
    }

    public async Task<Invitation?> FindFirstAsync(Guid organizationId, CancellationToken cancellationToken) =>
        await db.Users.IgnoreQueryFilters().AnyAsync(user => user.OrganizationId == organizationId, cancellationToken)
            ? null
            : await db.Invitations.IgnoreQueryFilters().SingleOrDefaultAsync(invitation => invitation.OrganizationId == organizationId, cancellationToken);

    public Task SaveFirstAsync(Invitation invitation, CancellationToken cancellationToken) => SaveInSystemScopeAsync(cancellationToken);

    /// <summary>The scope is open for this one save only.</summary>
    private async Task SaveInSystemScopeAsync(CancellationToken cancellationToken)
    {
        using (systemScope.Begin())
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
