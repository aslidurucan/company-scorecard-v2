namespace Scorecard.Domain.Identity;

/// <summary>Session lifetimes (spec 0002, Req 5); configurable, <see cref="Default"/> holds the spec's.</summary>
public sealed record SessionLifetime(TimeSpan Access, TimeSpan Idle, TimeSpan Absolute)
{
    public static SessionLifetime Default { get; } = new(TimeSpan.FromMinutes(15), TimeSpan.FromDays(7), TimeSpan.FromDays(30));
}

public enum SessionRevokeReason
{
    Logout,
    RefreshTokenReused,

    /// <summary>An owner changed the user's role (spec 0009, Req 1).</summary>
    RoleChanged,

    /// <summary>An owner disabled the user (spec 0009, Req 2).</summary>
    UserDisabled,

    /// <summary>The user set a new password with a link (spec 0011, Req 4).</summary>
    PasswordReset,
}

/// <summary>
/// One signed-in browser (spec 0002, Req 5–7). It ends after <see cref="SessionLifetime.Idle"/> unused,
/// <see cref="SessionLifetime.Absolute"/> after opening, or when revoked; each deadline is exclusive.
/// </summary>
public sealed class Session
{
    private Session()
    {
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public Guid OrganizationId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset LastUsedAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public SessionRevokeReason? RevokeReason { get; private set; }

    public static Session Open(Guid userId, Guid organizationId, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        UserId = userId,
        OrganizationId = organizationId,
        CreatedAt = now,
        LastUsedAt = now,
    };

    public DateTimeOffset EndsAt(SessionLifetime lifetime)
    {
        var idle = LastUsedAt + lifetime.Idle;
        var absolute = CreatedAt + lifetime.Absolute;
        return idle < absolute ? idle : absolute;
    }

    public bool IsActive(DateTimeOffset now, SessionLifetime lifetime) => RevokedAt is null && now < EndsAt(lifetime);

    public void Touch(DateTimeOffset now) => LastUsedAt = now;

    public void Revoke(DateTimeOffset now, SessionRevokeReason reason)
    {
        if (RevokedAt is not null)
        {
            return;
        }

        RevokedAt = now;
        RevokeReason = reason;
    }
}
