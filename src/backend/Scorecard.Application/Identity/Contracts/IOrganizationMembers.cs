using Scorecard.Domain.Identity;

namespace Scorecard.Application.Identity.Contracts;

/// <summary>A user as other modules see one: no e-mail, no hash.</summary>
/// <param name="IsActive">False: disabled (spec 0009); keeps their records but can be given no new one.</param>
public sealed record OrganizationMember(Guid Id, string Name, Role Role, bool IsActive)
{
    /// <summary>The name as every screen shows it: the one place the suffix of a disabled user comes from (spec 0009, Req 2).</summary>
    public string Label => IsActive ? Name : $"{Name} (devre dışı)";
}

/// <summary>Tenancy &amp; Identity's public contract (FD-3): the session's organization's users.</summary>
public interface IOrganizationMembers
{
    Task<IReadOnlyList<OrganizationMember>> ListAsync(CancellationToken cancellationToken);
}
