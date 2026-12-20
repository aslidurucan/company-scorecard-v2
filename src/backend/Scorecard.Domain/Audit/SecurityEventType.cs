namespace Scorecard.Domain.Audit;

/// <summary>The sign-in and session events of spec 0002, Req 10 (append-only, BR-21).</summary>
public enum SecurityEventType
{
    LoginSucceeded,
    LoginFailed,
    AccountLocked,
    IpRateLimited,
    Logout,
    RefreshTokenReused,
}
