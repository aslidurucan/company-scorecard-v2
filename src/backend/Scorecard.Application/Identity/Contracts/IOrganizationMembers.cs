using Scorecard.Domain.Identity;

namespace Scorecard.Application.Identity.Contracts;

/// <summary>A user as other modules see one: no e-mail, no hash.</summary>
public sealed record OrganizationMember(Guid Id, string Name, Role Role);

/// <summary>Tenancy &amp; Identity's public contract (FD-3): the session's organization's users.</summary>
public interface IOrganizationMembers
{
    Task<IReadOnlyList<OrganizationMember>> ListAsync(CancellationToken cancellationToken);
}
