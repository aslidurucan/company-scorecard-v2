using Mediator;
using Scorecard.Application.Audit.Contracts;
using Scorecard.Application.Common;
using Scorecard.Application.Identity.Contracts;
using Scorecard.Domain.Audit;
using Scorecard.Domain.Identity;

namespace Scorecard.Application.Identity;

/// <summary>Silent refresh with the rotating refresh token (spec 0002, Req 5 and 7; ADR-0003).</summary>
[AnonymousRequest]
public sealed record RefreshCommand(string? RefreshToken, string Ip) : ICommand<RefreshResult>;

/// <summary>Null session: refused (401) — invalid, ended, or reused.</summary>
public sealed record RefreshResult(SignedIn? Session);

public sealed class RefreshHandler(
    TimeProvider clock,
    ISessionStore sessions,
    IUserDirectory users,
    ITokenIssuer tokens,
    IOrganizationDirectory organizations,
    ISecurityEventLog events,
    IUnitOfWork unitOfWork,
    SessionLifetime lifetime) : ICommandHandler<RefreshCommand, RefreshResult>
{
    private static readonly RefreshResult Refused = new((SignedIn?)null);

    public async ValueTask<RefreshResult> Handle(RefreshCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(command.RefreshToken))
        {
            return Refused;
        }

        var now = clock.GetUtcNow();
        RotateResult? result = null;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            result = await sessions.RotateAsync(command.RefreshToken, now, ct);
            if (result is { Status: RotateStatus.Reused, NewlyRevoked: true, Session: { } revoked })
            {
                events.Add(new SecurityEvent(SecurityEventType.RefreshTokenReused, now, command.Ip, revoked.OrganizationId, revoked.UserId));
            }
        }, cancellationToken);

        if (result!.Status == RotateStatus.Reused)
        {
            // After the revoke committed: whoever holds the session's tokens is out at once (Req 7).
            await sessions.DeactivateAsync(result.Session!.Id, cancellationToken);
            return Refused;
        }

        if (result.Status != RotateStatus.Rotated)
        {
            return Refused;
        }

        var session = result.Session!;
        var user = await users.FindByIdAsync(session.UserId, cancellationToken);
        if (user is null)
        {
            return Refused;
        }

        if (!user.IsActive)
        {
            // Disabling revokes every session, so this is the second line: the mark the rotation set again goes (spec 0009, Req 2).
            await sessions.DeactivateAsync(session.Id, cancellationToken);
            return Refused;
        }

        var organizationName = await organizations.GetNameAsync(user.OrganizationId, cancellationToken) ?? string.Empty;
        return new RefreshResult(new SignedIn(
            tokens.Issue(user.Id, user.OrganizationId, user.Role, session.Id, now),
            result.RefreshToken!,
            session.EndsAt(lifetime),
            new SessionProfile(user.DisplayName, user.Role.DisplayName(), organizationName, RolePermissions.Codes(user.Role))));
    }
}
