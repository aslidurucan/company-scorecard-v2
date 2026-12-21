using Scorecard.Application.Common;

namespace Scorecard.Infrastructure.Identity;

/// <summary>
/// The session's organization (spec 0003, Req 1; ADR-0004), read from the verified token on every use.
/// No signed-in user → <see cref="TenantContextMissingException"/>: a query stops, it never sees "everything".
/// </summary>
public sealed class TenantContext(ICurrentPrincipal principal) : ITenantContext
{
    public Guid OrganizationId
    {
        get
        {
            try
            {
                return principal.OrganizationId;
            }
            catch (InvalidOperationException exception)
            {
                throw new TenantContextMissingException(exception);
            }
        }
    }
}

/// <summary>For `dotnet ef` and other places with no session: every read of the organization fails.</summary>
public sealed class NoTenantContext : ITenantContext
{
    public Guid OrganizationId => throw new TenantContextMissingException();
}
