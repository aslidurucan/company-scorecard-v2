namespace Scorecard.Domain.Identity;

/// <summary>Exactly the four roles of spec 0002 (Req 1) and docs/domain.md; the RBAC matrix comes with spec 0003.</summary>
public enum Role
{
    Sahip,
    Satis,
    Finans,
    Goruntuleyici,
}

public static class Roles
{
    /// <summary>ASCII code stored in the database and carried in the token's <c>role</c> claim.</summary>
    public static string Code(this Role role) => role switch
    {
        Role.Sahip => "sahip",
        Role.Satis => "satis",
        Role.Finans => "finans",
        Role.Goruntuleyici => "goruntuleyici",
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, null),
    };

    /// <summary>The name the top bar shows.</summary>
    public static string DisplayName(this Role role) => role switch
    {
        Role.Sahip => "Sahip",
        Role.Satis => "Satış",
        Role.Finans => "Finans",
        Role.Goruntuleyici => "Görüntüleyici",
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, null),
    };

    public static bool TryParse(string? code, out Role role)
    {
        foreach (var candidate in Enum.GetValues<Role>())
        {
            if (string.Equals(candidate.Code(), code, StringComparison.Ordinal))
            {
                role = candidate;
                return true;
            }
        }

        role = default;
        return false;
    }
}
