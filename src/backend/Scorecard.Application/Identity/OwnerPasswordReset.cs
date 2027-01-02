using Scorecard.Application.Audit.Contracts;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Identity;

namespace Scorecard.Application.Identity;

public enum OwnerPasswordResetAnswer
{
    Ok,
    UnknownEmail,
    NotAnOwner,
    Disabled,

    /// <summary>The organization has another active owner, who can make the link.</summary>
    AnotherOwner,
}

/// <param name="Token">The link's secret part; shown once, never stored. Null unless <see cref="OwnerPasswordResetAnswer.Ok"/>.</param>
public sealed record OwnerPasswordResetResult(OwnerPasswordResetAnswer Answer, string? Token = null, DateTimeOffset? ExpiresAt = null);

/// <summary>
/// A password link for an organization's only owner (spec 0011, Req 2; ADR-0007). Deliberately no Mediator request and not
/// registered in the API: only the operator's command calls it (architecture test). It has no session and no organization
/// context.
/// </summary>
public sealed class OwnerPasswordReset(
    TimeProvider clock,
    IUnitOfWork unitOfWork,
    IUserDirectory directory,
    IUserAccess users,
    IPasswordResetStore resets,
    IBusinessEventLog events)
{
    /// <summary>
    /// Every owner's row is held meanwhile, so none of them stops being one. Someone who becomes an owner at that moment is
    /// not seen: the outcome is as if the command had run just before (plan 0011, Risks 6).
    /// </summary>
    public Task<Result<OwnerPasswordResetResult>> CreateAsync(string? email, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteWithRetryAsync<OwnerPasswordResetResult>(async ct =>
        {
            if (await directory.FindByEmailAsync(Email.Normalize(email), ct) is not { } found)
            {
                return new OwnerPasswordResetResult(OwnerPasswordResetAnswer.UnknownEmail);
            }

            var owners = await users.LockOwnersAcrossAsync(found.OrganizationId, ct);
            var owner = owners.SingleOrDefault(user => user.Id == found.Id);
            if (owner is null)
            {
                return new OwnerPasswordResetResult(OwnerPasswordResetAnswer.NotAnOwner);
            }

            if (!owner.IsActive)
            {
                return new OwnerPasswordResetResult(OwnerPasswordResetAnswer.Disabled);
            }

            if (owners.Any(other => other.Id != owner.Id && other.IsActive))
            {
                return new OwnerPasswordResetResult(OwnerPasswordResetAnswer.AnotherOwner);
            }

            var now = clock.GetUtcNow();
            var (token, reset) = resets.Replace(await resets.LockAcrossAsync(owner.Id, ct), owner, issuedBy: null, now);
            events.Add(PasswordResetEvents.CreatedByOperator(reset, now));
            await resets.SaveAcrossAsync(ct);
            return new OwnerPasswordResetResult(OwnerPasswordResetAnswer.Ok, token, reset.ExpiresAt);
        }, cancellationToken);
}
