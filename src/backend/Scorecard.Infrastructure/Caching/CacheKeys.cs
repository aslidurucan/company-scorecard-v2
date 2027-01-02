using System.Security.Cryptography;
using System.Text;

namespace Scorecard.Infrastructure.Caching;

/// <summary>
/// The only place Redis keys are built (docs/conventions.md, Known traps). Tenant data lives under
/// <c>tenant:{id}:…</c>. Sign-in and session keys are global by nature and live under <c>auth:…</c>: they hold
/// no tenant data, only a session's active mark and brute-force counters. E-mails appear only as a SHA-256
/// hash in keys, never in clear.
/// </summary>
public static class CacheKeys
{
    public static string Tenant(Guid organizationId, string suffix) => $"tenant:{organizationId:N}:{suffix}";

    public static string Session(Guid sessionId) => $"auth:session:{sessionId:N}";

    /// <summary>Real failures since the last success: the lock is decided from these.</summary>
    public static string Failures(string normalizedEmail) => $"auth:fail:{Hash(normalizedEmail)}";

    /// <summary>Attempts counted before their password is checked (pending and failed): the budget.</summary>
    public static string Attempts(string normalizedEmail) => $"auth:attempt:{Hash(normalizedEmail)}";

    public static string Lock(string normalizedEmail) => $"auth:lock:{Hash(normalizedEmail)}";

    public static string IpAttempts(string ip) => $"auth:ip:{ip}";

    public static string IpEvent(string ip, long window) => $"auth:ip-event:{ip}:{window}";

    /// <summary>Attempts to open or accept an invitation, apart from sign-in's (spec 0008, Req 3).</summary>
    public static string InvitationIpAttempts(string ip) => $"auth:invite-ip:{ip}";

    public static string InvitationIpEvent(string ip, long window) => $"auth:invite-ip:event:{ip}:{window}";

    /// <summary>Attempts to open or use a password link, apart from both others (spec 0011, Req 4).</summary>
    public static string PasswordResetIpAttempts(string ip) => $"auth:reset-ip:{ip}";

    public static string PasswordResetIpEvent(string ip, long window) => $"auth:reset-ip:event:{ip}:{window}";

    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
