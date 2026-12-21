namespace Scorecard.Application.Identity.Contracts;

/// <summary>Tenancy &amp; Identity's public contract for other modules (FD-3): the organization's name.</summary>
public interface IOrganizationDirectory
{
    Task<string?> GetNameAsync(Guid organizationId, CancellationToken cancellationToken);
}
