namespace Scorecard.Domain.Common;

/// <summary>
/// A business record of exactly one organization (FD-6; spec 0003, Req 1). Every such record is read and
/// written only within the session's organization: the persistence layer enforces it, no handler has to.
/// </summary>
public interface ITenantOwned
{
    Guid OrganizationId { get; }
}
