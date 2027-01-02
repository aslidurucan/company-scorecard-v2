using Scorecard.Domain.Common;

namespace Scorecard.Domain.Identity;

/// <summary>A person of exactly one organization with exactly one role (spec 0002, Req 1).</summary>
public sealed class User : ITenantOwned
{
    private User()
    {
    }

    public Guid Id { get; private set; }

    public Guid OrganizationId { get; private set; }

    /// <summary>Normalized with <see cref="Identity.Email.Normalize"/>; unique system-wide.</summary>
    public string Email { get; private set; } = string.Empty;

    public string DisplayName { get; private set; } = string.Empty;

    public Role Role { get; private set; }

    /// <summary>A one-way password hash; never the password (spec 0002, Req 11).</summary>
    public string PasswordHash { get; private set; } = string.Empty;

    /// <summary>Since when the user cannot sign in (spec 0009, Req 2); null while active. Users are never deleted.</summary>
    public DateTimeOffset? DisabledAt { get; private set; }

    /// <summary>Raised by every change, so a change made from an old screen is refused (spec 0009, Req 5).</summary>
    public int Version { get; private set; }

    public bool IsActive => DisabledAt is null;

    /// <summary>May manage the organization's users now (spec 0009, Req 3).</summary>
    public bool IsActiveOwner => IsActive && Role == Role.Sahip;

    public static User Create(Guid organizationId, string email, string displayName, Role role, string passwordHash) => new()
    {
        Id = Guid.NewGuid(),
        OrganizationId = organizationId,
        Email = Identity.Email.Normalize(email),
        DisplayName = displayName,
        Role = role,
        PasswordHash = passwordHash,
    };

    public void ChangeRole(Role role)
    {
        Role = role;
        Version++;
    }

    public void Disable(DateTimeOffset now)
    {
        DisabledAt = now;
        Version++;
    }

    /// <summary>The new password's hash replaces the old one (spec 0011, Req 4).</summary>
    public void ChangePassword(string passwordHash)
    {
        PasswordHash = passwordHash;
        Version++;
    }

    public void Enable()
    {
        DisabledAt = null;
        Version++;
    }
}
