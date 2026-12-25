using Mediator;
using Scorecard.Application.Audit.Contracts;
using Scorecard.Application.Common;
using Scorecard.Domain.Audit;
using Scorecard.Domain.Identity;

namespace Scorecard.Application.Identity;

/// <summary>"Çıkış" closes only this session (spec 0002, Req 6). Works with an expired access token.</summary>
[AnonymousRequest]
public sealed record LogoutCommand(string? RefreshToken, string Ip) : ICommand;

/// <summary>
/// Order (ADR-0003): deactivate first — if Redis is down nothing is written and the caller gets 503; then
/// revoke and record in one transaction; then deactivate again, so a refresh that re-activated the session
/// while the revoke waited for its row is undone. Any failure surfaces (503) and the cookie stays.
/// </summary>
public sealed class LogoutHandler(
    TimeProvider clock,
    ISessionStore sessions,
    ISecurityEventLog events,
    IUnitOfWork unitOfWork) : ICommandHandler<LogoutCommand>
{
    public async ValueTask<Unit> Handle(LogoutCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(command.RefreshToken))
        {
            return Unit.Value;
        }

        var sessionId = await sessions.FindSessionIdAsync(command.RefreshToken, cancellationToken);
        if (sessionId is not { } id)
        {
            return Unit.Value;
        }

        var now = clock.GetUtcNow();
        await sessions.DeactivateAsync(id, cancellationToken);
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            if (await sessions.RevokeAsync(id, now, SessionRevokeReason.Logout, ct) is { } revoked)
            {
                events.Add(new SecurityEvent(SecurityEventType.Logout, now, command.Ip, revoked.OrganizationId, revoked.UserId));
            }
        }, cancellationToken);
        await sessions.DeactivateAsync(id, cancellationToken);
        return Unit.Value;
    }
}
