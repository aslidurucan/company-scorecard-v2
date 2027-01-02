using Scorecard.Application.Common;
using Scorecard.Application.Identity.Contracts;
using Scorecard.Domain.Identity;

namespace Scorecard.Application.Quotes;

/// <summary>
/// Which quotes the session sees, and whom it may name as owner (spec 0004, Req 4; docs/security.md, RBAC matrix).
/// Sahip and Finans see all; every other role only its own (fail closed). Made from the verified session only.
/// </summary>
public sealed class QuoteAccess
{
    private readonly Role role;

    private QuoteAccess(Guid userId, Role role)
    {
        UserId = userId;
        this.role = role;
    }

    public Guid UserId { get; }

    public bool SeesAll => role is Role.Sahip or Role.Finans;

    public bool CanWrite => RolePermissions.Allows(role, Permission.QuotesWrite);

    public static QuoteAccess For(ICurrentPrincipal principal) => new(principal.UserId, principal.Role);

    /// <summary>The active users this session may give a quote to: Sahip any Sahip or Satış, Satış itself, others no one.</summary>
    public IReadOnlyList<OrganizationMember> SelectableOwners(IEnumerable<OrganizationMember> members) => role switch
    {
        Role.Sahip => [.. members.Where(member => member.IsActive && member.Role is Role.Sahip or Role.Satis)],
        Role.Satis => [.. members.Where(member => member.IsActive && member.Id == UserId)],
        _ => [],
    };

    /// <summary>The owner filter's users: those with a quote, for who sees all. Satış never gets another user's name.</summary>
    public IReadOnlyList<OrganizationMember> FilterOwners(IEnumerable<OrganizationMember> members, IReadOnlyCollection<Guid> owners) =>
        SeesAll ? [.. members.Where(member => owners.Contains(member.Id))] : [];
}
