namespace Scorecard.Application.Common;

/// <summary>
/// The organization every business record is read and written in (spec 0003, Req 1): the session's.
/// No session → <see cref="TenantContextMissingException"/>; never "all organizations".
/// </summary>
public interface ITenantContext
{
    Guid OrganizationId { get; }
}
