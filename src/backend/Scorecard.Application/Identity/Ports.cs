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

/// <param name="Actor">Null: not in the session's organization.</param>
/// <param name="Target">Null: no such user in the session's organization, or none was asked for.</param>
public sealed record LockedUsers(User? Actor, User? Target);

/// <summary>
/// Users read with their row held until the transaction ends (spec 0009, ADR-0006). Whoever opens a session or makes an
/// invitation link holds the user's row shared; changing a role or access locks it, so the two never overlap. Lock order
/// everywhere: users (by id), then sessions, then invitations, then password links. One exception: using a password link
/// locks it before the sessions, which is safe only because the same user's row is held first (ADR-0007).
/// </summary>
public interface IUserAccess
{
    /// <summary>Across organizations, for sign-in: the user as they are now, unchangeable until the commit.</summary>
    Task<User?> HoldForSignInAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>The same for a user of the session's organization.</summary>
    Task<User?> HoldAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Both users of the session's organization, locked for a change and tracked.</summary>
    Task<LockedUsers> LockAsync(Guid actorId, Guid? targetId, CancellationToken cancellationToken);

    /// <summary>Across organizations, for work that has no session: locks the user a password link belongs to.</summary>
    Task<User?> LockAcrossAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Across organizations, for the operator's command: locks that organization's owners, disabled ones included.</summary>
    Task<IReadOnlyList<User>> LockOwnersAcrossAsync(Guid organizationId, CancellationToken cancellationToken);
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

    /// <summary>Lifts the e-mail's lock and resets its counts (spec 0011, Req 4); throws when Redis does not confirm it.</summary>
    Task UnlockAsync(string normalizedEmail, CancellationToken cancellationToken);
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

    /// <summary>
    /// Marks the session active for request checks (until it can end at the latest). Called before the commit, while the
    /// session's or its user's row is held: a change that ends the session then always removes the mark after it (ADR-0006).
    /// </summary>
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

    /// <summary>
    /// Inside a unit of work that locked the user: revokes every session of theirs. Returns all whose mark may still be in
    /// Redis, for <see cref="DeactivateAllAsync"/>: also those revoked earlier, in case their mark could not be removed then.
    /// </summary>
    Task<IReadOnlyList<Guid>> RevokeAllAsync(Guid userId, DateTimeOffset now, SessionRevokeReason reason, CancellationToken cancellationToken);

    /// <summary>Removes the sessions' active marks; throws when Redis does not confirm it.</summary>
    Task DeactivateAllAsync(IReadOnlyList<Guid> sessionIds, CancellationToken cancellationToken);

    Task<bool> IsActiveAsync(Guid sessionId, CancellationToken cancellationToken);
}

/// <summary>A new password's one-way hash (spec 0008, Req 3).</summary>
public interface IPasswordHashing
{
    string Hash(string password);
}

/// <summary>A new invitation link: the token is shown once, only the hash is stored (spec 0008, Req 3).</summary>
public sealed record InvitationLink(string Token, string TokenHash);

/// <summary>
/// Pending invitations (spec 0008, ADR-0005). Without "across organizations" a method sees and writes the session's
/// organization only; the others are for work that has no session: accepting, and the operator's command.
/// </summary>
public interface IInvitationStore
{
    InvitationLink NewLink();

    Task<IReadOnlyList<Invitation>> ListAsync(CancellationToken cancellationToken);

    /// <summary>The invitation if it is in the session's organization; otherwise null, whether it exists elsewhere or not.</summary>
    Task<Invitation?> FindAsync(Guid invitationId, CancellationToken cancellationToken);

    /// <summary>Someone in the session's organization already has this pending invitation, expired ones included.</summary>
    Task<bool> IsInvitedAsync(string normalizedEmail, CancellationToken cancellationToken);

    /// <summary>A user of the session's organization has this e-mail. Says nothing about other organizations.</summary>
    Task<bool> IsMemberAsync(string normalizedEmail, CancellationToken cancellationToken);

    /// <summary>Inside a unit of work: the organization's pending invitations whose present link this user made, locked (spec 0009, Req 4).</summary>
    Task<IReadOnlyList<Invitation>> LockIssuedByAsync(Guid userId, CancellationToken cancellationToken);

    void Add(Invitation invitation);

    /// <summary>Accepted or cancelled: the row goes (ADR-0005).</summary>
    void Remove(Invitation invitation);

    /// <summary>Across organizations: the invitation this link belongs to, expired or not.</summary>
    Task<Invitation?> FindByTokenAsync(string token, CancellationToken cancellationToken);

    /// <summary>Across organizations: the invitation goes and its user comes, written at once inside the running transaction.</summary>
    Task AcceptAsync(Invitation invitation, User user, CancellationToken cancellationToken);

    /// <summary>Across organizations: another organization with exactly this name.</summary>
    Task<bool> OrganizationNameExistsAsync(string name, CancellationToken cancellationToken);

    /// <summary>Across organizations: a new organization and its first owner's invitation, written at once.</summary>
    Task OpenAsync(Organization organization, Invitation firstOwner, CancellationToken cancellationToken);

    /// <summary>Across organizations: the invitation of an organization that has no user yet; otherwise null.</summary>
    Task<Invitation?> FindFirstAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>Across organizations: writes the renewed first invitation at once.</summary>
    Task SaveFirstAsync(Invitation invitation, CancellationToken cancellationToken);
}

/// <summary>A new password link: the token is shown once, only the hash is stored (spec 0011, Req 3).</summary>
public sealed record PasswordResetLink(string Token, string TokenHash);

/// <summary>
/// Pending password links (spec 0011, ADR-0007), at most one per user, expired ones included until replaced. "Across" is
/// for work that has no session: using a link, and the operator's command. Whoever locks a user's link holds the user's
/// row already; only a leaving owner's links to others are locked without it, and last of all.
/// </summary>
public interface IPasswordResetStore
{
    PasswordResetLink NewLink();

    /// <summary>The link of a user of the session's organization.</summary>
    Task<PasswordReset?> FindAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>The same, held until the transaction ends.</summary>
    Task<PasswordReset?> LockAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Locks the user's own link and, when <paramref name="issuedToo"/>, those they made for others, in the session's organization.</summary>
    Task<IReadOnlyList<PasswordReset>> LockOfAsync(Guid userId, bool issuedToo, CancellationToken cancellationToken);

    void Add(PasswordReset reset);

    /// <summary>Used, cancelled or replaced: the row goes.</summary>
    void Remove(PasswordReset reset);

    /// <summary>Across organizations: the user's password link this token is, expired or not.</summary>
    Task<PasswordReset?> FindByTokenAsync(string token, CancellationToken cancellationToken);

    /// <summary>Across organizations: <see cref="LockAsync"/>.</summary>
    Task<PasswordReset?> LockAcrossAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Across organizations: writes what is staged, at once inside the running transaction.</summary>
    Task SaveAcrossAsync(CancellationToken cancellationToken);
}

/// <summary>Guesses against password links (spec 0011, Req 4): one counter per IP, apart from sign-in's and the invitations'.</summary>
public interface IPasswordResetThrottle
{
    Task<IpAttempt> RegisterPasswordResetAttemptAsync(string ip, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>Guesses against invitation links (spec 0008, Req 3): one counter per IP for previewing and accepting, apart from sign-in's.</summary>
public interface IInvitationThrottle
{
    Task<IpAttempt> RegisterInvitationAttemptAsync(string ip, DateTimeOffset now, CancellationToken cancellationToken);
}
