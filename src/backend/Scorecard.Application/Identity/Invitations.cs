using Mediator;
using Scorecard.Application.Audit.Contracts;
using Scorecard.Application.Common;
using Scorecard.Application.Identity.Contracts;
using Scorecard.Domain.Common;
using Scorecard.Domain.Identity;

namespace Scorecard.Application.Identity;

/// <param name="Token">The link's secret part; shown this once, never stored. The client builds the address.</param>
public sealed record InvitationReadyDto(Guid Id, string Token, DateTimeOffset ExpiresAt);

/// <param name="Status"><see cref="UserStatus.Invited"/> or <see cref="UserStatus.InviteExpired"/>.</param>
public sealed record InvitationDetailDto(
    Guid Id, string Name, string Email, string Role, string OrganizationName, string Status, DateTimeOffset ExpiresAt);

/// <summary>Invites a person into the session's organization (spec 0008, Req 2).</summary>
/// <param name="Role">A role code: sahip, satis, finans or goruntuleyici.</param>
[RequiresPermission(Permission.UsersWrite)]
public sealed record CreateInvitationCommand(string? Name, string? Email, string? Role) : ICommand<Result<InvitationReadyDto>>;

/// <summary>One pending invitation. Another organization's, a missing or a malformed id: the same not-found.</summary>
[RequiresPermission(Permission.UsersRead)]
public sealed record GetInvitationQuery(string Id) : IQuery<InvitationDetailDto>, ITargetsRecord
{
    public string? RecordId => Id;
}

/// <summary>A new link and seven more days; the old link stops working at once (Req 4).</summary>
[RequiresPermission(Permission.UsersWrite)]
public sealed record RenewInvitationCommand(string Id) : ICommand<Result<InvitationReadyDto>>, ITargetsRecord
{
    public string? RecordId => Id;
}

[RequiresPermission(Permission.UsersWrite)]
public sealed record CancelInvitationCommand(string Id) : ICommand<Result<Unit>>, ITargetsRecord
{
    public string? RecordId => Id;
}

public sealed class CreateInvitationHandler(
    ICurrentPrincipal principal,
    TimeProvider clock,
    IUnitOfWork unitOfWork,
    IUserAccess users,
    IInvitationStore invitations,
    IBusinessEventLog events) : ICommandHandler<CreateInvitationCommand, Result<InvitationReadyDto>>
{
    public async ValueTask<Result<InvitationReadyDto>> Handle(CreateInvitationCommand command, CancellationToken cancellationToken) =>
        await unitOfWork.ExecuteWithRetryAsync<InvitationReadyDto>(async ct =>
        {
            if (!await users.HoldsOwnerAsync(principal, ct))
            {
                return Error.SessionEnded;
            }

            var errors = new FieldErrors();
            var name = PersonName.Read("name", command.Name, errors);
            var email = Email.Normalize(command.Email);
            if (email.Length == 0)
            {
                errors.Add("email", FieldReason.Required);
            }
            else if (!Email.IsValid(email))
            {
                errors.Add("email", FieldReason.Invalid);
            }

            // The invitation first, then the user: a person being accepted meanwhile is seen as one or the other.
            else if (await invitations.IsInvitedAsync(email, ct))
            {
                errors.Add("email", FieldReason.AlreadyInvited);
            }
            else if (await invitations.IsMemberAsync(email, ct))
            {
                errors.Add("email", FieldReason.AlreadyMember);
            }

            if (!Roles.TryParse(command.Role, out var role))
            {
                errors.Add("role", string.IsNullOrWhiteSpace(command.Role) ? FieldReason.Required : FieldReason.Unknown);
            }

            if (errors.Any)
            {
                return errors.ToError();
            }

            var now = clock.GetUtcNow();
            var link = invitations.NewLink();
            var invitation = Invitation.Create(principal.OrganizationId, email, name!, role, link.TokenHash, principal.UserId, now);
            invitations.Add(invitation);
            events.Add(InvitationEvents.ByUser(BusinessEventType.InvitationCreated, principal, invitation, now));
            return new InvitationReadyDto(invitation.Id, link.Token, invitation.ExpiresAt);
        }, cancellationToken);
}

public sealed class GetInvitationHandler(TimeProvider clock, IInvitationStore invitations, IOrganizationDirectory organizations)
    : IQueryHandler<GetInvitationQuery, InvitationDetailDto>
{
    public async ValueTask<InvitationDetailDto> Handle(GetInvitationQuery query, CancellationToken cancellationToken)
    {
        var invitation = await invitations.RequireAsync(query.Id, cancellationToken);
        var organizationName = await organizations.GetNameAsync(invitation.OrganizationId, cancellationToken) ?? string.Empty;
        return new InvitationDetailDto(
            invitation.Id, invitation.DisplayName, invitation.Email, invitation.Role.DisplayName(), organizationName,
            UserStatus.Of(invitation, clock.GetUtcNow()), invitation.ExpiresAt);
    }
}

public sealed class RenewInvitationHandler(
    ICurrentPrincipal principal,
    TimeProvider clock,
    IUnitOfWork unitOfWork,
    IUserAccess users,
    IInvitationStore invitations,
    IBusinessEventLog events) : ICommandHandler<RenewInvitationCommand, Result<InvitationReadyDto>>
{
    public async ValueTask<Result<InvitationReadyDto>> Handle(RenewInvitationCommand command, CancellationToken cancellationToken) =>
        await unitOfWork.ExecuteWithRetryAsync<InvitationReadyDto>(async ct =>
        {
            if (!await users.HoldsOwnerAsync(principal, ct))
            {
                return Error.SessionEnded;
            }

            var invitation = await invitations.RequireAsync(command.Id, ct);
            var now = clock.GetUtcNow();
            var link = invitations.NewLink();
            invitation.Renew(link.TokenHash, principal.UserId, now);
            events.Add(InvitationEvents.ByUser(BusinessEventType.InvitationRenewed, principal, invitation, now));
            return new InvitationReadyDto(invitation.Id, link.Token, invitation.ExpiresAt);
        }, cancellationToken);
}

public sealed class CancelInvitationHandler(
    ICurrentPrincipal principal,
    TimeProvider clock,
    IUnitOfWork unitOfWork,
    IInvitationStore invitations,
    IBusinessEventLog events) : ICommandHandler<CancelInvitationCommand, Result<Unit>>
{
    public async ValueTask<Result<Unit>> Handle(CancelInvitationCommand command, CancellationToken cancellationToken) =>
        await unitOfWork.ExecuteWithRetryAsync<Unit>(async ct =>
        {
            var invitation = await invitations.RequireAsync(command.Id, ct);
            invitations.Remove(invitation);
            events.Add(InvitationEvents.ByUser(BusinessEventType.InvitationCancelled, principal, invitation, clock.GetUtcNow()));
            return Unit.Value;
        }, cancellationToken);
}

internal static class InvitationLookup
{
    /// <summary>
    /// The session's user is still an active owner and stays one until the commit (spec 0009, Req 4): a link is made before
    /// they stop being one, and is cancelled with that, or not at all.
    /// </summary>
    public static async Task<bool> HoldsOwnerAsync(this IUserAccess users, ICurrentPrincipal principal, CancellationToken cancellationToken) =>
        await users.HoldAsync(principal.UserId, cancellationToken) is { IsActiveOwner: true };

    public static async Task<Invitation> RequireAsync(this IInvitationStore invitations, string id, CancellationToken cancellationToken) =>
        (Guid.TryParse(id, out var invitationId) ? await invitations.FindAsync(invitationId, cancellationToken) : null)
        ?? throw new NotFoundException("invitation", id);
}

/// <summary>Who acted on an invitation, for the event log (spec 0008, Req 6): ids only.</summary>
internal static class InvitationEvents
{
    public static BusinessEvent ByUser(BusinessEventType type, ICurrentPrincipal principal, Invitation invitation, DateTimeOffset now) =>
        new(type, now, invitation.OrganizationId, principal.UserId, $"invitation={invitation.Id} actor=user");

    public static BusinessEvent ByOperator(BusinessEventType type, Invitation invitation, DateTimeOffset now) =>
        new(type, now, invitation.OrganizationId, UserId: null, $"invitation={invitation.Id} actor=operator");

    public static BusinessEvent ByInvitee(BusinessEventType type, Invitation invitation, DateTimeOffset now) =>
        new(type, now, invitation.OrganizationId, UserId: null, $"invitation={invitation.Id} actor=invitee");

    public static BusinessEvent Accepted(Invitation invitation, User user, DateTimeOffset now) =>
        new(BusinessEventType.InvitationAccepted, now, invitation.OrganizationId, UserId: null, $"invitation={invitation.Id} actor=invitee user={user.Id}");
}
