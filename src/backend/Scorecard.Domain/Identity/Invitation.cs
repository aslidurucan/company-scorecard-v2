using Scorecard.Domain.Common;

namespace Scorecard.Domain.Identity;

/// <summary>
/// A pending invitation to one organization (spec 0008, Req 2–4). Only pending ones exist: accepting and cancelling
/// delete the row, so a used, cancelled, renewed or never issued link is the same "not found" (ADR-0005).
/// </summary>
public sealed class Invitation : ITenantOwned
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    private Invitation()
    {
    }

    public Guid Id { get; private set; }

    public Guid OrganizationId { get; private set; }

    /// <summary>Normalized with <see cref="Identity.Email.Normalize"/>; unique within the organization.</summary>
    public string Email { get; private set; } = string.Empty;

    public string DisplayName { get; private set; } = string.Empty;

    public Role Role { get; private set; }

    /// <summary>The link's one-way hash; never the link (Req 3). Changes with every renewal, so it is also the row's version.</summary>
    public string TokenHash { get; private set; } = string.Empty;

    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>Who made the present link: the owner who created or last renewed it; null: the operator (spec 0009, Req 4).</summary>
    public Guid? IssuedBy { get; private set; }

    public static Invitation Create(
        Guid organizationId, string email, string displayName, Role role, string tokenHash, Guid? issuedBy, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        OrganizationId = organizationId,
        Email = Identity.Email.Normalize(email),
        DisplayName = displayName,
        Role = role,
        TokenHash = tokenHash,
        ExpiresAt = now + Lifetime,
        IssuedBy = issuedBy,
    };

    /// <summary>True until the moment it ends: at <see cref="ExpiresAt"/> it is already invalid.</summary>
    public bool IsValid(DateTimeOffset now) => now < ExpiresAt;

    /// <summary>A new link and seven days from now; the old link stops working. An expired invitation can be renewed too.</summary>
    public void Renew(string tokenHash, Guid? issuedBy, DateTimeOffset now)
    {
        IssuedBy = issuedBy;
        TokenHash = tokenHash;
        ExpiresAt = now + Lifetime;
    }
}
