namespace Scorecard.Application.Audit.Contracts;

/// <summary>What happened to a business record (spec 0004 and 0006, Req 12), an organization or an invitation (spec 0008, Req 6).</summary>
public enum BusinessEventType
{
    QuoteOpened,
    QuoteDraftEdited,
    QuoteStatusChanged,
    QuoteRevised,
    JobOpened,
    OrganizationOpened,
    InvitationCreated,
    InvitationRenewed,
    InvitationCancelled,
    InvitationAccepted,

    /// <summary>Accepting was refused: the e-mail already belongs to a user, here or in another organization.</summary>
    InvitationEmailRefused,

    /// <summary>Spec 0009, Req 7: an owner changed another user's role, closed their access or opened it again.</summary>
    UserRoleChanged,
    UserDisabled,
    UserEnabled,

    /// <summary>Spec 0011, Req 6: a link to set a new password was made, ended early with a role or access change, or used.</summary>
    PasswordResetLinkCreated,
    PasswordResetLinkCancelled,
    PasswordResetCompleted,
}

/// <param name="UserId">Who did it; null when nobody was signed in: the operator, the invited person (spec 0008) or whoever used a password link (spec 0011).</param>
/// <param name="Detail">Ids, states and numbers only: never a title, a note or an amount (docs/security.md, KVKK).</param>
public sealed record BusinessEvent(BusinessEventType Type, DateTimeOffset OccurredAt, Guid OrganizationId, Guid? UserId, string Detail);

/// <summary>The Audit module's public contract for business events (append-only, BR-21).</summary>
public interface IBusinessEventLog
{
    /// <summary>Stages the event in the current unit of work: it is written with the change or not at all.</summary>
    void Add(BusinessEvent businessEvent);
}
