using Scorecard.Application.Audit.Contracts;
using Scorecard.Domain.Identity;

namespace Scorecard.Application.Identity;

/// <summary>Who acted on an invitation, for the event log (spec 0008, Req 6).</summary>
internal static class InvitationEvents
{
    public static BusinessEvent ByOperator(BusinessEventType type, Invitation invitation, DateTimeOffset now) =>
        new(type, now, invitation.OrganizationId, UserId: null, $"invitation={invitation.Id} actor=operator");
}
