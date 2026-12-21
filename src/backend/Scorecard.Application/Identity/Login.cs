using Mediator;
using Scorecard.Application.Audit.Contracts;
using Scorecard.Application.Common;
using Scorecard.Application.Identity.Contracts;
using Scorecard.Domain.Audit;
using Scorecard.Domain.Identity;

namespace Scorecard.Application.Identity;

/// <summary>Sign-in with e-mail and password (spec 0002, Req 1–4). Empty fields are a failed sign-in, not a 400.</summary>
[AnonymousRequest]
public sealed record LoginCommand(string? Email, string? Password, string Ip) : ICommand<LoginResult>;

public enum LoginStatus
{
    Succeeded,
    InvalidCredentials,
    Locked,
    RateLimited,
}

/// <summary>What the top bar shows: "Ad Soyad · Rol · Kurum"; and the role's permission codes for the menu (spec 0003).</summary>
public sealed record SessionProfile(string Name, string Role, string OrganizationName, IReadOnlyList<string> Permissions);

public sealed record SignedIn(AccessToken AccessToken, string RefreshToken, DateTimeOffset RefreshExpiresAt, SessionProfile Profile);

public sealed record LoginResult(LoginStatus Status, SignedIn? Session = null);

/// <summary>
/// Order: IP limit → e-mail lock → password. An unknown e-mail goes through the same steps and verifies a
/// dummy hash, so its answer and cost match a wrong password (Req 2). The failure that reaches the limit
/// locks the e-mail and is already answered as locked.
/// </summary>
public sealed class LoginHandler(
    TimeProvider clock,
    ILoginThrottle throttle,
    IUserDirectory users,
    IPasswordVerifier passwords,
    ISessionStore sessions,
    ITokenIssuer tokens,
    IOrganizationDirectory organizations,
    ISecurityEventLog events,
    IUnitOfWork unitOfWork,
    SessionLifetime lifetime) : ICommandHandler<LoginCommand, LoginResult>
{
    public async ValueTask<LoginResult> Handle(LoginCommand command, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();

        var ipAttempt = await throttle.RegisterIpAttemptAsync(command.Ip, now, cancellationToken);
        if (ipAttempt.Limited)
        {
            if (ipAttempt.FirstInWindow)
            {
                await RecordAsync([new SecurityEvent(SecurityEventType.IpRateLimited, now, command.Ip)], cancellationToken);
            }

            return new LoginResult(LoginStatus.RateLimited);
        }

        var email = Email.Normalize(command.Email);
        var user = await users.FindByEmailAsync(email, cancellationToken);

        var reservation = await throttle.ReserveAttemptAsync(email, now, cancellationToken);
        if (reservation.Status != ReservationStatus.Reserved)
        {
            // Over budget answers as a lock does (the user cannot tell); the record says which it was (review round 2, I-1).
            var detail = reservation.Status == ReservationStatus.Locked ? "locked" : "over-budget";
            await RecordAsync([Failed(now, command.Ip, user, detail)], cancellationToken);
            return new LoginResult(LoginStatus.Locked);
        }

        var attemptId = reservation.AttemptId!;

        if (!passwords.Verify(user, command.Password ?? string.Empty))
        {
            var lockedNow = await throttle.RegisterFailureAsync(email, attemptId, now, cancellationToken);
            var failed = Failed(now, command.Ip, user, "invalid-credentials");
            if (!lockedNow)
            {
                await RecordAsync([failed], cancellationToken);
                return new LoginResult(LoginStatus.InvalidCredentials);
            }

            await RecordAsync([failed, new SecurityEvent(SecurityEventType.AccountLocked, now, command.Ip, user?.OrganizationId, user?.Id)], cancellationToken);
            return new LoginResult(LoginStatus.Locked);
        }

        var signedInUser = user!;
        await throttle.ResetAsync(email, cancellationToken);

        OpenedSession? opened = null;
        await unitOfWork.ExecuteInTransactionAsync(_ =>
        {
            opened = sessions.Open(signedInUser, now);
            events.Add(new SecurityEvent(SecurityEventType.LoginSucceeded, now, command.Ip, signedInUser.OrganizationId, signedInUser.Id));
            return Task.CompletedTask;
        }, cancellationToken);
        await sessions.ActivateAsync(opened!.Session, now, cancellationToken);

        var accessToken = tokens.Issue(signedInUser.Id, signedInUser.OrganizationId, signedInUser.Role, opened.Session.Id, now);
        var organizationName = await organizations.GetNameAsync(signedInUser.OrganizationId, cancellationToken) ?? string.Empty;
        return new LoginResult(LoginStatus.Succeeded, new SignedIn(
            accessToken,
            opened.RefreshToken,
            opened.Session.EndsAt(lifetime),
            new SessionProfile(signedInUser.DisplayName, signedInUser.Role.DisplayName(), organizationName, RolePermissions.Codes(signedInUser.Role))));
    }

    private static SecurityEvent Failed(DateTimeOffset now, string ip, User? user, string detail) =>
        new(SecurityEventType.LoginFailed, now, ip, user?.OrganizationId, user?.Id, detail);

    private Task RecordAsync(IReadOnlyList<SecurityEvent> entries, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(_ =>
        {
            foreach (var entry in entries)
            {
                events.Add(entry);
            }

            return Task.CompletedTask;
        }, cancellationToken);
}
