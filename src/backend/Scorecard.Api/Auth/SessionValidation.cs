using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Scorecard.Application.Common;
using Scorecard.Application.Identity;
using Scorecard.Domain.Identity;

namespace Scorecard.Api.Auth;

/// <summary>
/// After the signature and lifetime check: the token's session must still be active (ADR-0003). A logged-out
/// or revoked session is refused at once (AC-8, AC-9). Redis unreachable → the exception becomes 503.
/// </summary>
public static class SessionValidation
{
    public static async Task OnTokenValidatedAsync(TokenValidatedContext context)
    {
        if (!TokenPrincipal.TryRead(context.Principal, out var principal))
        {
            context.Fail("The token does not carry a valid sub, tid, role and sid.");
            return;
        }

        var sessions = context.HttpContext.RequestServices.GetRequiredService<ISessionStore>();
        if (!await sessions.IsActiveAsync(principal.SessionId, context.HttpContext.RequestAborted))
        {
            context.Fail("The session is not active.");
        }
    }
}

/// <summary>The current user from the validated token (spec 0002, Req 9).</summary>
public sealed class HttpCurrentPrincipal(IHttpContextAccessor accessor) : ICurrentPrincipal
{
    private TokenPrincipal Current =>
        TokenPrincipal.TryRead(accessor.HttpContext?.User, out var principal)
            ? principal
            : throw new InvalidOperationException("No authenticated principal; the endpoint must require authentication.");

    public Guid UserId => Current.UserId;

    public Guid OrganizationId => Current.OrganizationId;

    public Role Role => Current.Role;

    public Guid SessionId => Current.SessionId;
}

internal sealed record TokenPrincipal(Guid UserId, Guid OrganizationId, Role Role, Guid SessionId)
{
    public static bool TryRead(ClaimsPrincipal? user, out TokenPrincipal principal)
    {
        principal = null!;
        if (user is null
            || !Guid.TryParse(user.FindFirstValue("sub"), out var userId)
            || !Guid.TryParse(user.FindFirstValue("tid"), out var organizationId)
            || !Roles.TryParse(user.FindFirstValue("role"), out var role)
            || !Guid.TryParse(user.FindFirstValue("sid"), out var sessionId))
        {
            return false;
        }

        principal = new TokenPrincipal(userId, organizationId, role, sessionId);
        return true;
    }
}
