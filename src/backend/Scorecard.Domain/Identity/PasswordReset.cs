using Scorecard.Domain.Common;

namespace Scorecard.Domain.Identity;

/// <summary>
/// A pending link that lets one user set a new password (spec 0011, Req 3). Only pending ones exist: using and cancelling
/// delete the row, a new link replaces it under a new id, so every link that no longer works is the same "not found"
/// (ADR-0007). Nothing on it ever changes.
/// </summary>
public sealed class PasswordReset : ITenantOwned
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    private PasswordReset()
    {
    }

    /// <summary>Which link an owner's screen showed: a new one always has another id.</summary>
    public Guid Id { get; private set; }

    public Guid OrganizationId { get; private set; }

    /// <summary>Whose password it sets; at most one link per user.</summary>
    public Guid UserId { get; private set; }

    /// <summary>The link's one-way hash; never the link.</summary>
    public string TokenHash { get; private set; } = string.Empty;

    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>The owner who made it; null: the operator.</summary>
    public Guid? IssuedBy { get; private set; }

    public static PasswordReset Create(User user, string tokenHash, Guid? issuedBy, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        OrganizationId = user.OrganizationId,
        UserId = user.Id,
        TokenHash = tokenHash,
        ExpiresAt = now + Lifetime,
        IssuedBy = issuedBy,
    };

    /// <summary>True until the moment it ends: at <see cref="ExpiresAt"/> it is already invalid.</summary>
    public bool IsValid(DateTimeOffset now) => now < ExpiresAt;
}
