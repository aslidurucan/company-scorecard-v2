using Scorecard.Domain.Identity;

namespace Scorecard.Application.Common;

/// <summary>
/// The signed-in user as the server verified it (spec 0002, Req 9): organization and role come from the
/// validated session token, never from what the client says.
/// </summary>
public interface ICurrentPrincipal
{
    Guid UserId { get; }

    Guid OrganizationId { get; }

    Role Role { get; }

    Guid SessionId { get; }
}
