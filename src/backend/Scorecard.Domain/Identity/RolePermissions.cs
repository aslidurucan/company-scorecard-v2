using System.Collections.Frozen;

namespace Scorecard.Domain.Identity;

/// <summary>
/// The single source of the RBAC matrix (spec 0003, Req 3): an allowlist. Whatever is not listed here is
/// refused — an unknown role has nothing, a new permission belongs to no role until it is added here.
/// </summary>
public static class RolePermissions
{
    private static readonly FrozenDictionary<Role, FrozenSet<Permission>> Matrix = new Dictionary<Role, FrozenSet<Permission>>
    {
        [Role.Sahip] = FrozenSet.ToFrozenSet(
        [
            Permission.ScorecardRead, Permission.UsersRead, Permission.QuotesRead,
            Permission.JobsRead, Permission.ExpensesRead, Permission.TargetsWrite,
            Permission.QuotesWrite, Permission.UsersWrite,
        ]),
        [Role.Satis] = FrozenSet.ToFrozenSet([Permission.ScorecardRead, Permission.QuotesRead, Permission.JobsRead, Permission.QuotesWrite]),
        [Role.Finans] = FrozenSet.ToFrozenSet([Permission.ScorecardRead, Permission.QuotesRead, Permission.JobsRead, Permission.ExpensesRead]),
        [Role.Goruntuleyici] = FrozenSet.ToFrozenSet([Permission.ScorecardRead]),
    }.ToFrozenDictionary();

    public static IReadOnlySet<Permission> For(Role role) =>
        Matrix.TryGetValue(role, out var permissions) ? permissions : FrozenSet<Permission>.Empty;

    public static bool Allows(Role role, Permission permission) => For(role).Contains(permission);

    /// <summary>The role's permission codes, ordinal order: what the session profile carries.</summary>
    public static IReadOnlyList<string> Codes(Role role) =>
        [.. For(role).Select(permission => permission.Code()).Order(StringComparer.Ordinal)];
}
