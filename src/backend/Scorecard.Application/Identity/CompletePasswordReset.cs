using Mediator;
using Scorecard.Application.Audit.Contracts;
using Scorecard.Application.Common;
using Scorecard.Application.Identity.Contracts;
using Scorecard.Domain.Audit;
using Scorecard.Domain.Common;
using Scorecard.Domain.Identity;

namespace Scorecard.Application.Identity;

/// <summary>Whose password the link sets (spec 0011, Req 4). No session: the link itself is the proof (ADR-0007).</summary>
[AnonymousRequest]
public sealed record PreviewPasswordResetQuery(string? Token, string Ip) : IQuery<PasswordResetPreview>;

/// <summary>Sets the new password and uses the link up.</summary>
[AnonymousRequest]
public sealed record CompletePasswordResetCommand(string? Token, string? Password, string Ip) : ICommand<Result<PasswordResetAnswer>>;

public enum PasswordResetAnswer
{
    Ok,

    /// <summary>Expired, used, replaced, cancelled or never issued: one answer, which one is not told.</summary>
    Invalid,

    RateLimited,
}

public sealed record PasswordResetPreviewDto(string OrganizationName, string Name, string Email);

public sealed record PasswordResetPreview(PasswordResetAnswer Answer, PasswordResetPreviewDto? Reset = null);

public sealed class PreviewPasswordResetHandler(
    TimeProvider clock,
    PasswordResetGate gate,
    IPasswordResetStore resets,
    IUserDirectory users,
    IOrganizationDirectory organizations) : IQueryHandler<PreviewPasswordResetQuery, PasswordResetPreview>
{
    public async ValueTask<PasswordResetPreview> Handle(PreviewPasswordResetQuery query, CancellationToken cancellationToken)
    {
        if (!await gate.AllowsAsync(query.Ip, cancellationToken))
        {
            return new PasswordResetPreview(PasswordResetAnswer.RateLimited);
        }

        var reset = await resets.FindByTokenAsync(query.Token ?? string.Empty, cancellationToken);
        if (reset?.IsValid(clock.GetUtcNow()) != true
            || await users.FindByIdAsync(reset.UserId, cancellationToken) is not { IsActive: true } user)
        {
            return new PasswordResetPreview(PasswordResetAnswer.Invalid);
        }

        var organizationName = await organizations.GetNameAsync(user.OrganizationId, cancellationToken) ?? string.Empty;
        return new PasswordResetPreview(PasswordResetAnswer.Ok, new PasswordResetPreviewDto(organizationName, user.DisplayName, user.Email));
    }
}

/// <summary>
/// Order: IP limit → link → password, hashed before anything is locked. Then one transaction: the user's row is locked and
/// the link read again, so a link used, replaced or cancelled meanwhile sets nothing. The password, the used link, the
/// revoked sessions and the event are written; Redis goes last, before the commit — the sessions' marks, then the
/// account's lock. If Redis does not confirm, nothing is committed, the caller gets 503 and the link still works (ADR-0007).
/// </summary>
public sealed class CompletePasswordResetHandler(
    TimeProvider clock,
    PasswordResetGate gate,
    IUnitOfWork unitOfWork,
    IPasswordResetStore resets,
    IUserAccess users,
    IPasswordHashing passwords,
    ISessionStore sessions,
    ILoginThrottle throttle,
    IBusinessEventLog events) : ICommandHandler<CompletePasswordResetCommand, Result<PasswordResetAnswer>>
{
    public async ValueTask<Result<PasswordResetAnswer>> Handle(CompletePasswordResetCommand command, CancellationToken cancellationToken)
    {
        if (!await gate.AllowsAsync(command.Ip, cancellationToken))
        {
            return PasswordResetAnswer.RateLimited;
        }

        var found = await resets.FindByTokenAsync(command.Token ?? string.Empty, cancellationToken);
        if (found?.IsValid(clock.GetUtcNow()) != true)
        {
            return PasswordResetAnswer.Invalid;
        }

        if (PasswordRule.Check(command.Password) is { } reason)
        {
            var errors = new FieldErrors();
            errors.Add("password", reason);
            return errors.ToError();
        }

        var passwordHash = passwords.Hash(command.Password!);
        return await unitOfWork.ExecuteWithRetryAsync<PasswordResetAnswer>(async ct =>
        {
            var user = await users.LockAcrossAsync(found.UserId, ct);
            var reset = await resets.LockAcrossAsync(found.UserId, ct);
            var now = clock.GetUtcNow();
            if (user is not { IsActive: true } || reset?.Id != found.Id || !reset.IsValid(now))
            {
                return PasswordResetAnswer.Invalid;
            }

            user.ChangePassword(passwordHash);
            resets.Remove(reset);
            events.Add(PasswordResetEvents.Completed(reset, now));
            var ended = await sessions.RevokeAllAsync(user.Id, now, SessionRevokeReason.PasswordReset, ct);
            await resets.SaveAcrossAsync(ct);

            await sessions.DeactivateAllAsync(ended, ct);
            await throttle.UnlockAsync(user.Email, ct);
            return PasswordResetAnswer.Ok;
        }, cancellationToken);
    }
}

/// <summary>The limit on trying password links, shared by previewing and completing; a crossing is recorded once per window.</summary>
public sealed class PasswordResetGate(TimeProvider clock, IPasswordResetThrottle throttle, ISecurityEventLog events, IUnitOfWork unitOfWork)
{
    public async Task<bool> AllowsAsync(string ip, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var attempt = await throttle.RegisterPasswordResetAttemptAsync(ip, now, cancellationToken);
        if (attempt is { Limited: true, FirstInWindow: true })
        {
            await unitOfWork.ExecuteInTransactionAsync(_ =>
            {
                events.Add(new SecurityEvent(SecurityEventType.IpRateLimited, now, ip, Detail: "password-reset"));
                return Task.CompletedTask;
            }, cancellationToken);
        }

        return !attempt.Limited;
    }
}
