namespace Scorecard.Domain.Audit;

/// <summary>
/// The sign-in and session events of spec 0002, Req 10, and the access events of spec 0003, Req 5
/// (append-only, BR-21).
/// </summary>
public enum SecurityEventType
{
    LoginSucceeded,
    LoginFailed,
    AccountLocked,
    IpRateLimited,
    Logout,
    RefreshTokenReused,

    /// <summary>A role asked for a function it has no permission for (403).</summary>
    AccessDenied,

    /// <summary>A single record was asked for and not found: another organization's, missing or malformed (404).</summary>
    RecordNotFound,
}
