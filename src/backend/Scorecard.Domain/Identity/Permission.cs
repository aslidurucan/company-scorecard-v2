namespace Scorecard.Domain.Identity;

/// <summary>
/// The cells of the RBAC matrix (spec 0003, Req 3; docs/security.md). Functions that do not exist yet are
/// defined for the menu; a function without a permission is open to no one.
/// </summary>
public enum Permission
{
    ScorecardRead,
    UsersRead,
    QuotesRead,
    JobsRead,
    ExpensesRead,
    TargetsWrite,
    QuotesWrite,
    UsersWrite,
}

public static class Permissions
{
    /// <summary>The ASCII code the profile carries to the client and the event log records.</summary>
    public static string Code(this Permission permission) => permission switch
    {
        Permission.ScorecardRead => "scorecard.read",
        Permission.UsersRead => "users.read",
        Permission.QuotesRead => "quotes.read",
        Permission.JobsRead => "jobs.read",
        Permission.ExpensesRead => "expenses.read",
        Permission.TargetsWrite => "targets.write",
        Permission.QuotesWrite => "quotes.write",
        Permission.UsersWrite => "users.write",
        _ => throw new ArgumentOutOfRangeException(nameof(permission), permission, null),
    };
}
