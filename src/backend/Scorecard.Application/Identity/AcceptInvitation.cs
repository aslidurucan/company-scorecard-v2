using Mediator;
using Scorecard.Application.Audit.Contracts;
using Scorecard.Application.Common;
using Scorecard.Application.Identity.Contracts;
using Scorecard.Domain.Audit;
using Scorecard.Domain.Common;
using Scorecard.Domain.Identity;

namespace Scorecard.Application.Identity;

/// <summary>What the link shows before accepting (spec 0008, Req 3). No session: the link itself is the proof.</summary>
[AnonymousRequest]
public sealed record PreviewInvitationQuery(string? Token, string Ip) : IQuery<InvitationPreview>;

/// <summary>Sets the password and turns the invitation into a user.</summary>
[AnonymousRequest]
public sealed record AcceptInvitationCommand(string? Token, string? Password, string Ip) : ICommand<Result<InvitationAnswer>>;

public enum InvitationAnswer
{
    Ok,

    /// <summary>Expired, used, cancelled, renewed or never issued: one answer, which one is not told.</summary>
    Invalid,

    /// <summary>The e-mail already belongs to a user, somewhere; where is not told.</summary>
    Unusable,

    RateLimited,
}

public sealed record InvitationPreviewDto(string OrganizationName, string Name, string Email, string Role);

public sealed record InvitationPreview(InvitationAnswer Answer, InvitationPreviewDto? Invitation = null);

public sealed class PreviewInvitationHandler(
    TimeProvider clock,
    InvitationGate gate,
    IInvitationStore invitations,
    IOrganizationDirectory organizations) : IQueryHandler<PreviewInvitationQuery, InvitationPreview>
{
    public async ValueTask<InvitationPreview> Handle(PreviewInvitationQuery query, CancellationToken cancellationToken)
    {
        if (!await gate.AllowsAsync(query.Ip, cancellationToken))
        {
            return new InvitationPreview(InvitationAnswer.RateLimited);
        }

        var invitation = await invitations.FindByTokenAsync(query.Token ?? string.Empty, cancellationToken);
        if (invitation is null || !invitation.IsValid(clock.GetUtcNow()))
        {
            return new InvitationPreview(InvitationAnswer.Invalid);
        }

        var organizationName = await organizations.GetNameAsync(invitation.OrganizationId, cancellationToken) ?? string.Empty;
        return new InvitationPreview(
            InvitationAnswer.Ok,
            new InvitationPreviewDto(organizationName, invitation.DisplayName, invitation.Email, invitation.Role.DisplayName()));
    }
}

/// <summary>
/// Order: IP limit → link → password → e-mail → accept. The invitation goes and the user comes in one transaction, so
/// of two operations on one invitation only one can win; the loser sees an invalid link.
/// </summary>
public sealed class AcceptInvitationHandler(
    TimeProvider clock,
    InvitationGate gate,
    IUnitOfWork unitOfWork,
    IInvitationStore invitations,
    IUserDirectory users,
    IPasswordHashing passwords,
    IBusinessEventLog events) : ICommandHandler<AcceptInvitationCommand, Result<InvitationAnswer>>
{
    public async ValueTask<Result<InvitationAnswer>> Handle(AcceptInvitationCommand command, CancellationToken cancellationToken)
    {
        if (!await gate.AllowsAsync(command.Ip, cancellationToken))
        {
            return InvitationAnswer.RateLimited;
        }

        var result = await unitOfWork.ExecuteWithRetryAsync<InvitationAnswer>(async ct =>
        {
            var now = clock.GetUtcNow();
            var invitation = await invitations.FindByTokenAsync(command.Token ?? string.Empty, ct);
            if (invitation is null || !invitation.IsValid(now))
            {
                return InvitationAnswer.Invalid;
            }

            if (PasswordRule.Check(command.Password) is { } reason)
            {
                var errors = new FieldErrors();
                errors.Add("password", reason);
                return errors.ToError();
            }

            if (await users.FindByEmailAsync(invitation.Email, ct) is not null)
            {
                // A success value, not an Error: an Error would roll the event back (plan 0008, L-2).
                events.Add(InvitationEvents.ByInvitee(BusinessEventType.InvitationEmailRefused, invitation, now));
                return InvitationAnswer.Unusable;
            }

            var user = User.Create(
                invitation.OrganizationId, invitation.Email, invitation.DisplayName, invitation.Role, passwords.Hash(command.Password!));
            events.Add(InvitationEvents.Accepted(invitation, user, now));
            await invitations.AcceptAsync(invitation, user, ct);
            return InvitationAnswer.Ok;
        }, cancellationToken);

        return result.Error?.Kind == ErrorKind.Conflict ? InvitationAnswer.Invalid : result;
    }
}

/// <summary>The limit on trying links, shared by previewing and accepting; a crossing is recorded once per window.</summary>
public sealed class InvitationGate(TimeProvider clock, IInvitationThrottle throttle, ISecurityEventLog events, IUnitOfWork unitOfWork)
{
    public async Task<bool> AllowsAsync(string ip, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var attempt = await throttle.RegisterInvitationAttemptAsync(ip, now, cancellationToken);
        if (attempt is { Limited: true, FirstInWindow: true })
        {
            await unitOfWork.ExecuteInTransactionAsync(_ =>
            {
                events.Add(new SecurityEvent(SecurityEventType.IpRateLimited, now, ip, Detail: "invitation"));
                return Task.CompletedTask;
            }, cancellationToken);
        }

        return !attempt.Limited;
    }
}
