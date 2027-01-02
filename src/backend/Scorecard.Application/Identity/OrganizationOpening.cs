using Scorecard.Application.Audit.Contracts;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Identity;

namespace Scorecard.Application.Identity;

/// <param name="Token">The first owner's link; shown once, never stored.</param>
/// <param name="NameTaken">Another organization has this name: a warning, not a refusal (Req 1).</param>
public sealed record OpenedOrganization(Guid OrganizationId, string Token, DateTimeOffset ExpiresAt, bool NameTaken);

public sealed record FirstInvitation(string Token, DateTimeOffset ExpiresAt);

/// <summary>
/// Opening an organization (spec 0008, Req 1; ADR-0005). Deliberately no Mediator request and not registered in the
/// API: only the operator's command calls it (architecture test). It has no session and no organization context.
/// </summary>
public sealed class OrganizationOpening(
    TimeProvider clock,
    IUnitOfWork unitOfWork,
    IInvitationStore invitations,
    IUserDirectory users,
    IBusinessEventLog events)
{
    public const string NameField = "name";
    public const string OwnerNameField = "ownerName";
    public const string OwnerEmailField = "ownerEmail";

    /// <summary>The organization and its first owner's invitation, both or neither.</summary>
    public Task<Result<OpenedOrganization>> OpenAsync(string? name, string? ownerName, string? ownerEmail, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteWithRetryAsync<OpenedOrganization>(async ct =>
        {
            var errors = new FieldErrors();
            var organizationName = PersonName.Read(NameField, name, errors);
            var displayName = PersonName.Read(OwnerNameField, ownerName, errors);
            var email = Email.Normalize(ownerEmail);
            if (email.Length == 0)
            {
                errors.Add(OwnerEmailField, FieldReason.Required);
            }
            else if (!Email.IsValid(email))
            {
                errors.Add(OwnerEmailField, FieldReason.Invalid);
            }
            else if (await users.FindByEmailAsync(email, ct) is not null)
            {
                errors.Add(OwnerEmailField, FieldReason.AlreadyMember);
            }

            if (errors.Any)
            {
                return errors.ToError();
            }

            var now = clock.GetUtcNow();
            var nameTaken = await invitations.OrganizationNameExistsAsync(organizationName!, ct);
            var link = invitations.NewLink();
            var organization = Organization.Create(organizationName!);
            var invitation = Invitation.Create(organization.Id, email, displayName!, Role.Sahip, link.TokenHash, issuedBy: null, now);
            events.Add(InvitationEvents.ByOperator(BusinessEventType.OrganizationOpened, invitation, now));
            events.Add(InvitationEvents.ByOperator(BusinessEventType.InvitationCreated, invitation, now));
            await invitations.OpenAsync(organization, invitation, ct);
            return new OpenedOrganization(organization.Id, link.Token, invitation.ExpiresAt, nameTaken);
        }, cancellationToken);

    /// <summary>
    /// A new link for the first owner while nobody has joined yet. <see cref="Error.InvalidState"/>: no such
    /// organization, or it already has a user — from then on its owner manages the invitations.
    /// </summary>
    public Task<Result<FirstInvitation>> RenewFirstInvitationAsync(Guid organizationId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteWithRetryAsync<FirstInvitation>(async ct =>
        {
            if (await invitations.FindFirstAsync(organizationId, ct) is not { } invitation)
            {
                return Error.InvalidState;
            }

            var now = clock.GetUtcNow();
            var link = invitations.NewLink();
            invitation.Renew(link.TokenHash, issuedBy: null, now);
            events.Add(InvitationEvents.ByOperator(BusinessEventType.InvitationRenewed, invitation, now));
            await invitations.SaveFirstAsync(invitation, ct);
            return new FirstInvitation(link.Token, invitation.ExpiresAt);
        }, cancellationToken);
}
