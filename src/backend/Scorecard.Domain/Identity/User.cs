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

    public static User Create(Guid organizationId, string email, string displayName, Role role, string passwordHash) => new()
    {
        Id = Guid.NewGuid(),
        OrganizationId = organizationId,
        Email = Identity.Email.Normalize(email),
        DisplayName = displayName,
        Role = role,
        PasswordHash = passwordHash,
    };
}
