using Mediator;
using Scorecard.Application.Audit.Contracts;
using Scorecard.Application.Common;
using Scorecard.Application.Identity.Contracts;
using Scorecard.Domain.Common;
using Scorecard.Domain.Identity;

namespace Scorecard.Application.Identity;

/// <summary>Gives another active user of the organization a role (spec 0009, Req 1). The same role changes nothing.</summary>
/// <param name="Role">A role code: sahip, satis, finans or goruntuleyici.</param>
/// <param name="Version">The version the screen showed (Req 5).</param>
[RequiresPermission(Permission.UsersWrite)]
public sealed record ChangeUserRoleCommand(string Id, string? Role, int? Version) : ICommand<Result<UserDetailDto>>, ITargetsRecord
{
    public string? RecordId => Id;
}

/// <summary>Closes another user's access; the user and their records stay (spec 0009, Req 2).</summary>
[RequiresPermission(Permission.UsersWrite)]
public sealed record DisableUserCommand(string Id, int? Version) : ICommand<Result<UserDetailDto>>, ITargetsRecord
{
    public string? RecordId => Id;
}

/// <summary>Lets a disabled user sign in again, with the old password and role (spec 0009, Req 2).</summary>
[RequiresPermission(Permission.UsersWrite)]
public sealed record EnableUserCommand(string Id, int? Version) : ICommand<Result<UserDetailDto>>, ITargetsRecord
{
    public string? RecordId => Id;
}

public sealed class ChangeUserRoleHandler(UserAdministration administration) : ICommandHandler<ChangeUserRoleCommand, Result<UserDetailDto>>
{
    public async ValueTask<Result<UserDetailDto>> Handle(ChangeUserRoleCommand command, CancellationToken cancellationToken) =>
        await administration.ChangeAsync(command.Id, command.Version, mustBeActive: true, user =>
        {
            if (!Roles.TryParse(command.Role, out var role))
            {
                var errors = new FieldErrors();
                errors.Add("role", string.IsNullOrWhiteSpace(command.Role) ? FieldReason.Required : FieldReason.Unknown);
                return errors.ToError();
            }

            var from = user.Role;
            return from == role
                ? UserChange.None
                : new UserChange(
                    (changed, _) => changed.ChangeRole(role),
                    BusinessEventType.UserRoleChanged,
                    $"user={user.Id} from={from.Code()} to={role.Code()}",
                    SessionRevokeReason.RoleChanged);
        }, cancellationToken);
}

public sealed class DisableUserHandler(UserAdministration administration) : ICommandHandler<DisableUserCommand, Result<UserDetailDto>>
{
    public async ValueTask<Result<UserDetailDto>> Handle(DisableUserCommand command, CancellationToken cancellationToken) =>
        await administration.ChangeAsync(command.Id, command.Version, mustBeActive: true, user => new UserChange(
            (changed, now) => changed.Disable(now), BusinessEventType.UserDisabled, $"user={user.Id}", SessionRevokeReason.UserDisabled), cancellationToken);
}

public sealed class EnableUserHandler(UserAdministration administration) : ICommandHandler<EnableUserCommand, Result<UserDetailDto>>
{
    public async ValueTask<Result<UserDetailDto>> Handle(EnableUserCommand command, CancellationToken cancellationToken) =>
        await administration.ChangeAsync(command.Id, command.Version, mustBeActive: false, user => new UserChange(
            (changed, _) => changed.Enable(), BusinessEventType.UserEnabled, $"user={user.Id}", EndsSessions: null), cancellationToken);
}

/// <param name="Detail">The event's text: ids and role codes only (Req 7).</param>
/// <param name="EndsSessions">Why the user's sessions end with the change; null: they do not.</param>
public sealed record UserChange(Action<User, DateTimeOffset> Apply, BusinessEventType Event, string Detail, SessionRevokeReason? EndsSessions)
{
    /// <summary>Nothing to change: no write, no event, every session stays.</summary>
    public static Result<UserChange?> None { get; } = (UserChange?)null;
}

/// <summary>
/// The one way a user's role or access changes (spec 0009; ADR-0006). One transaction in a fixed order: both users' rows
/// are locked, the acting one must still be an active owner, then record (404), version (409), state and own record
/// (409), fields (400). The change, its revoked sessions, cancelled invitations, password links and events are written; the sessions'
/// Redis marks go last, before the commit: if that fails, nothing is committed and the caller gets 503.
/// </summary>
public sealed class UserAdministration(
    ICurrentPrincipal principal,
    TimeProvider clock,
    IUnitOfWork unitOfWork,
    IUserAccess users,
    ISessionStore sessions,
    IInvitationStore invitations,
    IPasswordResetStore resets,
    IOrganizationDirectory organizations,
    IBusinessEventLog events)
{
    /// <param name="mustBeActive">The state the change starts from: active, or disabled.</param>
    /// <param name="decide">What to change, from the locked user.</param>
    public Task<Result<UserDetailDto>> ChangeAsync(
        string id, int? version, bool mustBeActive, Func<User, Result<UserChange?>> decide, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteWithRetryAsync<UserDetailDto>(async ct =>
        {
            var (actor, target) = await users.LockAsync(principal.UserId, Guid.TryParse(id, out var userId) ? userId : null, ct);
            if (actor is not { IsActiveOwner: true })
            {
                return Error.SessionEnded;
            }

            if (target is null)
            {
                throw new NotFoundException("user", id);
            }

            if (target.Version != version)
            {
                return Error.Conflict;
            }

            if (target.Id == actor.Id || target.IsActive != mustBeActive)
            {
                return Error.InvalidState;
            }

            var decision = decide(target);
            if (!decision.IsSuccess)
            {
                return decision.Error!;
            }

            var organizationName = await organizations.GetNameAsync(target.OrganizationId, ct) ?? string.Empty;
            if (decision.Value is { } change)
            {
                await WriteAsync(target, change, ct);
            }

            var reset = await resets.FindAsync(target.Id, ct);
            return UserDetailDto.Of(target, organizationName, principal.UserId, PendingPasswordResetDto.Of(reset, clock.GetUtcNow()));
        }, cancellationToken);

    private async Task WriteAsync(User target, UserChange change, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        change.Apply(target, now);
        events.Add(new BusinessEvent(change.Event, now, target.OrganizationId, principal.UserId, change.Detail));

        IReadOnlyList<Guid> ended = change.EndsSessions is { } reason
            ? await sessions.RevokeAllAsync(target.Id, now, reason, cancellationToken)
            : [];

        // Req 4: whoever is no owner now leaves no working link behind. Creating and renewing hold the owner's row, so none slips in.
        if (!target.IsActiveOwner)
        {
            foreach (var invitation in await invitations.LockIssuedByAsync(target.Id, cancellationToken))
            {
                invitations.Remove(invitation);
                events.Add(InvitationEvents.ByUser(BusinessEventType.InvitationCancelled, principal, invitation, now));
            }
        }

        // Spec 0011, Req 3: the person's own password link ends with the change, and with ownership those they made for others.
        foreach (var reset in await resets.LockOfAsync(target.Id, issuedToo: !target.IsActiveOwner, cancellationToken))
        {
            resets.Remove(reset);
            if (reset.IsValid(now))
            {
                events.Add(PasswordResetEvents.ByUser(BusinessEventType.PasswordResetLinkCancelled, principal, reset, now));
            }
        }

        await unitOfWork.SaveAsync(cancellationToken);
        await sessions.DeactivateAllAsync(ended, cancellationToken);
    }
}
