using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Identity;
using Scorecard.Domain.Identity;
using Scorecard.Infrastructure.Caching;
using Scorecard.Infrastructure.Persistence;
using StackExchange.Redis;

namespace Scorecard.Infrastructure.Identity;

/// <summary>A refresh token: only its SHA-256 hash is stored (spec 0002, Req 11). Used once.</summary>
public sealed class RefreshTokenRow
{
    public Guid Id { get; set; }

    public Guid SessionId { get; set; }

    public string TokenHash { get; set; } = string.Empty;

    public DateTimeOffset IssuedAt { get; set; }

    public DateTimeOffset? UsedAt { get; set; }
}

/// <summary>
/// Sessions in PostgreSQL, their active mark in Redis (ADR-0003). Ordering rules that keep a revoked
/// session from coming back:
/// - sign-in and rotation activate the session <i>before</i> their transaction commits, while they hold the user's row
///   (sign-in) or the session's (rotation);
/// - revocation (reuse, logout) deactivates <i>after</i> its commit — so a revoke always removes the mark last;
/// - a role change, disabling or a new password deactivates <i>before</i> its commit, holding the user's and every session's row: whoever
///   could set a mark again has committed already or waits and then sees the change (ADR-0006).
/// The Redis TTL only cleans up; whether a session has ended is decided from its timestamps.
/// </summary>
public sealed class SessionStore(ScorecardDbContext db, IConnectionMultiplexer redis, SessionLifetime lifetime) : ISessionStore
{
    public OpenedSession Open(User user, DateTimeOffset now)
    {
        var session = Session.Open(user.Id, user.OrganizationId, now);
        db.Sessions.Add(session);
        return new OpenedSession(session, StageToken(session.Id, now));
    }

    public async Task ActivateAsync(Session session, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var remaining = session.EndsAt(lifetime) - now;
        if (remaining <= TimeSpan.Zero)
        {
            return;
        }

        await redis.GetDatabase().StringSetAsync(CacheKeys.Session(session.Id), "1", remaining);
    }

    public async Task<RotateResult> RotateAsync(string refreshToken, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var hash = SecretToken.Hash(refreshToken);

        // The conditional update decides the single winner; a concurrent second use waits for the row and gets 0.
        var used = await db.RefreshTokens
            .Where(token => token.TokenHash == hash && token.UsedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.UsedAt, now), cancellationToken);

        var row = await db.RefreshTokens.AsNoTracking().SingleOrDefaultAsync(token => token.TokenHash == hash, cancellationToken);
        if (row is null)
        {
            return new RotateResult(RotateStatus.Invalid);
        }

        var session = await LockAsync(row.SessionId, cancellationToken);
        if (session is null)
        {
            return new RotateResult(RotateStatus.Invalid);
        }

        if (used == 0)
        {
            var newlyRevoked = session.RevokedAt is null;
            session.Revoke(now, SessionRevokeReason.RefreshTokenReused);
            return new RotateResult(RotateStatus.Reused, session, NewlyRevoked: newlyRevoked);
        }

        if (!session.IsActive(now, lifetime))
        {
            return new RotateResult(RotateStatus.Inactive, session);
        }

        session.Touch(now);
        var next = StageToken(session.Id, now);
        await ActivateAsync(session, now, cancellationToken);
        return new RotateResult(RotateStatus.Rotated, session, next);
    }

    public async Task<Guid?> FindSessionIdAsync(string refreshToken, CancellationToken cancellationToken)
    {
        var hash = SecretToken.Hash(refreshToken);
        return await db.RefreshTokens.AsNoTracking()
            .Where(token => token.TokenHash == hash)
            .Select(token => (Guid?)token.SessionId)
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<Session?> RevokeAsync(Guid sessionId, DateTimeOffset now, SessionRevokeReason reason, CancellationToken cancellationToken)
    {
        var session = await LockAsync(sessionId, cancellationToken);
        if (session is null || session.RevokedAt is not null)
        {
            return null;
        }

        session.Revoke(now, reason);
        return session;
    }

    public Task DeactivateAsync(Guid sessionId, CancellationToken cancellationToken) =>
        redis.GetDatabase().KeyDeleteAsync(CacheKeys.Session(sessionId));

    public async Task<IReadOnlyList<Guid>> RevokeAllAsync(Guid userId, DateTimeOffset now, SessionRevokeReason reason, CancellationToken cancellationToken)
    {
        var oldest = now - lifetime.Absolute; // an older session has ended and its mark with it
        var sessions = await db.Sessions
            .FromSql($"SELECT * FROM sessions WHERE user_id = {userId} AND created_at > {oldest} ORDER BY id FOR UPDATE")
            .ToListAsync(cancellationToken);
        foreach (var session in sessions)
        {
            session.Revoke(now, reason);
        }

        return [.. sessions.Select(session => session.Id)];
    }

    public Task DeactivateAllAsync(IReadOnlyList<Guid> sessionIds, CancellationToken cancellationToken) =>
        sessionIds.Count == 0
            ? Task.CompletedTask
            : redis.GetDatabase().KeyDeleteAsync([.. sessionIds.Select(id => (RedisKey)CacheKeys.Session(id))]);

    public Task<bool> IsActiveAsync(Guid sessionId, CancellationToken cancellationToken) =>
        redis.GetDatabase().KeyExistsAsync(CacheKeys.Session(sessionId));

    /// <summary>Loads the session and holds its row until the transaction ends (raw SQL: Tenancy &amp; Identity only).</summary>
    private async Task<Session?> LockAsync(Guid sessionId, CancellationToken cancellationToken) =>
        (await db.Sessions.FromSql($"SELECT * FROM sessions WHERE id = {sessionId} FOR UPDATE").ToListAsync(cancellationToken))
            .SingleOrDefault();

    private string StageToken(Guid sessionId, DateTimeOffset now)
    {
        var token = SecretToken.New();
        db.RefreshTokens.Add(new RefreshTokenRow
        {
            Id = Guid.NewGuid(),
            SessionId = sessionId,
            TokenHash = SecretToken.Hash(token),
            IssuedAt = now,
        });
        return token;
    }
}
