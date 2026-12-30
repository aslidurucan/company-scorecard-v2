using Scorecard.Domain.Identity;
using Shouldly;

namespace Scorecard.UnitTests;

/// <summary>
/// Spec 0003, Req 3 and AC-5: the permission matrix is an allowlist and equals the spec's table. Spec 0005 added
/// quotes.write for Sahip and Satış, spec 0010 users.write for Sahip only.
/// </summary>
public class RolePermissionsTests
{
    /// <summary>The spec's matrix, written out cell by cell (docs/security.md, RBAC matrix v1).</summary>
    public static TheoryData<Role, Permission[]> Matrix => new()
    {
        { Role.Sahip, [Permission.ScorecardRead, Permission.UsersRead, Permission.QuotesRead, Permission.JobsRead, Permission.ExpensesRead, Permission.TargetsWrite, Permission.QuotesWrite, Permission.UsersWrite] },
        { Role.Satis, [Permission.ScorecardRead, Permission.QuotesRead, Permission.JobsRead, Permission.QuotesWrite] },
        { Role.Finans, [Permission.ScorecardRead, Permission.QuotesRead, Permission.JobsRead, Permission.ExpensesRead] },
        { Role.Goruntuleyici, [Permission.ScorecardRead] },
    };

    [Theory]
    [MemberData(nameof(Matrix))]
    public void EachRole_HasExactlyTheSpecsPermissions(Role role, Permission[] expected)
    {
        RolePermissions.For(role).OrderBy(p => p).ShouldBe(expected.OrderBy(p => p));
    }

    [Theory]
    [MemberData(nameof(Matrix))]
    public void Allows_IsTrueOnlyForListedPermissions(Role role, Permission[] expected)
    {
        foreach (var permission in Enum.GetValues<Permission>())
        {
            RolePermissions.Allows(role, permission).ShouldBe(expected.Contains(permission), $"{role} × {permission}");
        }
    }

    [Fact]
    public void UnknownRole_HasNothing()
    {
        RolePermissions.Allows((Role)99, Permission.ScorecardRead).ShouldBeFalse();
        RolePermissions.For((Role)99).ShouldBeEmpty();
    }

    [Fact]
    public void Codes_AreStableAndUnique()
    {
        Enum.GetValues<Permission>().Select(p => p.Code()).ShouldBe(
            ["scorecard.read", "users.read", "quotes.read", "jobs.read", "expenses.read", "targets.write", "quotes.write", "users.write"]);
    }

    [Fact]
    public void Codes_ForAProfile_AreSorted()
    {
        RolePermissions.Codes(Role.Satis).ShouldBe(["jobs.read", "quotes.read", "quotes.write", "scorecard.read"]);
    }
}
