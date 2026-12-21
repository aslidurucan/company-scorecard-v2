using System.Security.Cryptography;
using System.Text;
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
/// - rotation re-activates the session <i>before</i> its transaction commits, while it holds the session row;
/// - revocation (reuse, logout) deactivates <i>after</i> its commit — so a revoke always removes the mark last.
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
        var hash = Hash(refreshToken);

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
        var hash = Hash(refreshToken);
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

    public Task<bool> IsActiveAsync(Guid sessionId, CancellationToken cancellationToken) =>
        redis.GetDatabase().KeyExistsAsync(CacheKeys.Session(sessionId));

    private static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>Loads the session and holds its row until the transaction ends (raw SQL: Tenancy &amp; Identity only).</summary>
    private async Task<Session?> LockAsync(Guid sessionId, CancellationToken cancellationToken) =>
        (await db.Sessions.FromSql($"SELECT * FROM sessions WHERE id = {sessionId} FOR UPDATE").ToListAsync(cancellationToken))
            .SingleOrDefault();

    private string StageToken(Guid sessionId, DateTimeOffset now)
    {
        var token = Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        db.RefreshTokens.Add(new RefreshTokenRow
        {
            Id = Guid.NewGuid(),
            SessionId = sessionId,
            TokenHash = Hash(token),
            IssuedAt = now,
        });
        return token;
    }

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
