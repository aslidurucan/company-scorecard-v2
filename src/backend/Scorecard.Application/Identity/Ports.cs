using Scorecard.Domain.Identity;

namespace Scorecard.Application.Identity;

/// <summary>Users. Two lookups cross organizations by design — sign-in and refresh, Tenancy &amp; Identity only;
/// the rest see the session's organization only (spec 0003, Req 1).</summary>
public interface IUserDirectory
{
    /// <summary>Across organizations: the sign-in lookup.</summary>
    Task<User?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken);

    /// <summary>Across organizations: the refresh lookup (the session names the user).</summary>
    Task<User?> FindByIdAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>The session's organization's users.</summary>
    Task<IReadOnlyList<User>> ListAsync(CancellationToken cancellationToken);

    /// <summary>The user if it is in the session's organization; otherwise null, whether it exists elsewhere or not.</summary>
    Task<User?> FindAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>
/// Verifies a password against the user's one-way hash. With no user it verifies a dummy hash, so a
/// registered and an unknown e-mail cost the same (spec 0002, Req 2).
/// </summary>
public interface IPasswordVerifier
{
    bool Verify(User? user, string password);
}

/// <param name="Limited">The attempt is over the IP limit and is refused.</param>
/// <param name="FirstInWindow">The first refused attempt of this window: write the event once.</param>
public sealed record IpAttempt(bool Limited, bool FirstInWindow);

/// <summary>The outcome of reserving a sign-in attempt for an e-mail.</summary>
public enum ReservationStatus
{
    Reserved,
    Locked,
    OverBudget,
}

/// <summary>A reservation: its status and, when reserved, the attempt's id.</summary>
public sealed record AttemptReservation(ReservationStatus Status, string? AttemptId = null);

/// <summary>Brute-force state (spec 0002, Req 3 and 4); decisions follow <see cref="LoginThrottlePolicy"/>.</summary>
public interface ILoginThrottle
{
    Task<IpAttempt> RegisterIpAttemptAsync(string ip, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Counts the attempt for the e-mail before its password is checked, atomically with the lock check
    /// (review round 1, M-1): Locked, OverBudget (refused unchecked, no lock) or Reserved with the attempt's id
    /// for <see cref="RegisterFailureAsync"/>.
    /// </summary>
    Task<AttemptReservation> ReserveAttemptAsync(string normalizedEmail, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>The reserved attempt failed; true when this failure locked the e-mail.</summary>
    Task<bool> RegisterFailureAsync(string normalizedEmail, string attemptId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>A successful sign-in resets the failure count.</summary>
    Task ResetAsync(string normalizedEmail, CancellationToken cancellationToken);
}

public sealed record AccessToken(string Value, DateTimeOffset ExpiresAt);

/// <summary>Issues the short-lived signed access token (ADR-0003): sub, tid, role, sid.</summary>
public interface ITokenIssuer
{
    AccessToken Issue(Guid userId, Guid organizationId, Role role, Guid sessionId, DateTimeOffset now);
}

public sealed record OpenedSession(Session Session, string RefreshToken);

public enum RotateStatus
{
    Rotated,
    Invalid,
    Inactive,
    Reused,
}

/// <param name="NewlyRevoked">For <see cref="RotateStatus.Reused"/>: this call revoked the session.</param>
public sealed record RotateResult(RotateStatus Status, Session? Session = null, string? RefreshToken = null, bool NewlyRevoked = false);

/// <summary>Sessions and their rotating refresh tokens (ADR-0003). Only token hashes are stored.</summary>
public interface ISessionStore
{
    /// <summary>Stages a new session and its first refresh token in the current unit of work.</summary>
    OpenedSession Open(User user, DateTimeOffset now);

    /// <summary>Marks the session active for request checks (until it can end at the latest).</summary>
    Task ActivateAsync(Session session, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Inside a unit of work: uses the refresh token once (conditional update); a second use is reuse and
    /// revokes the session. On success the session is touched, a new token staged and the session re-activated.
    /// </summary>
    Task<RotateResult> RotateAsync(string refreshToken, DateTimeOffset now, CancellationToken cancellationToken);

    Task<Guid?> FindSessionIdAsync(string refreshToken, CancellationToken cancellationToken);

    /// <summary>Inside a unit of work: revokes the session; returns it when this call revoked it.</summary>
    Task<Session?> RevokeAsync(Guid sessionId, DateTimeOffset now, SessionRevokeReason reason, CancellationToken cancellationToken);

    /// <summary>Removes the session's active mark: its access tokens stop working at once.</summary>
    Task DeactivateAsync(Guid sessionId, CancellationToken cancellationToken);

    Task<bool> IsActiveAsync(Guid sessionId, CancellationToken cancellationToken);
}
