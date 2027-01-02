using Mediator;
using Scorecard.Application.Audit.Contracts;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Identity;

namespace Scorecard.Application.Identity;

/// <param name="Token">The link's secret part; shown this once, never stored. The client builds the address.</param>
public sealed record PasswordResetReadyDto(string Token, DateTimeOffset ExpiresAt);

/// <summary>A user's pending link as an owner sees it: that there is one and until when, never the link (spec 0011, Req 1).</summary>
/// <param name="Id">Sent back when a new link is made: another one meanwhile is a conflict.</param>
public sealed record PendingPasswordResetDto(Guid Id, DateTimeOffset ExpiresAt)
{
    /// <summary>Null when there is none or it has expired.</summary>
    public static PendingPasswordResetDto? Of(PasswordReset? reset, DateTimeOffset now) =>
        reset?.IsValid(now) == true ? new PendingPasswordResetDto(reset.Id, reset.ExpiresAt) : null;
}

/// <summary>A link with which another active user of the organization sets a new password (spec 0011, Req 1). The earlier link ends.</summary>
/// <param name="Version">The user's version the screen showed.</param>
/// <param name="PendingId">The pending link the screen showed; null: none.</param>
[RequiresPermission(Permission.UsersWrite)]
public sealed record CreatePasswordResetLinkCommand(string Id, int? Version, Guid? PendingId)
    : ICommand<Result<PasswordResetReadyDto>>, ITargetsRecord
{
    public string? RecordId => Id;
}

/// <summary>
/// The order of spec 0009's changes: both users' rows are locked, the acting one must still be an active owner, then record
/// (404), version and pending link (409), state and own record (409). The old password and the open sessions stay as they are.
/// </summary>
public sealed class CreatePasswordResetLinkHandler(
    ICurrentPrincipal principal,
    TimeProvider clock,
    IUnitOfWork unitOfWork,
    IUserAccess users,
    IPasswordResetStore resets,
    IBusinessEventLog events) : ICommandHandler<CreatePasswordResetLinkCommand, Result<PasswordResetReadyDto>>
{
    public async ValueTask<Result<PasswordResetReadyDto>> Handle(CreatePasswordResetLinkCommand command, CancellationToken cancellationToken) =>
        await unitOfWork.ExecuteWithRetryAsync<PasswordResetReadyDto>(async ct =>
        {
            var (actor, target) = await users.LockAsync(principal.UserId, Guid.TryParse(command.Id, out var userId) ? userId : null, ct);
            if (actor is not { IsActiveOwner: true })
            {
                return Error.SessionEnded;
            }

            if (target is null)
            {
                throw new NotFoundException("user", command.Id);
            }

            var now = clock.GetUtcNow();
            var pending = await resets.LockAsync(target.Id, ct);
            if (target.Version != command.Version || !WasSeen(pending, command.PendingId, now))
            {
                return Error.Conflict;
            }

            if (target.Id == actor.Id || !target.IsActive)
            {
                return Error.InvalidState;
            }

            var (token, reset) = resets.Replace(pending, target, principal.UserId, now);
            events.Add(PasswordResetEvents.ByUser(BusinessEventType.PasswordResetLinkCreated, principal, reset, now));
            return new PasswordResetReadyDto(token, reset.ExpiresAt);
        }, cancellationToken);

    /// <summary>The same link, or an expired one where the screen showed none.</summary>
    private static bool WasSeen(PasswordReset? pending, Guid? seen, DateTimeOffset now) =>
        pending?.Id == seen || (seen is null && !pending!.IsValid(now));
}

internal static class PasswordResetReplacement
{
    /// <summary>The user's one link from now on; the caller holds the user's row and read <paramref name="pending"/> after that.</summary>
    public static (string Token, PasswordReset Reset) Replace(
        this IPasswordResetStore resets, PasswordReset? pending, User user, Guid? issuedBy, DateTimeOffset now)
    {
        if (pending is not null)
        {
            resets.Remove(pending);
        }

        var link = resets.NewLink();
        var reset = PasswordReset.Create(user, link.TokenHash, issuedBy, now);
        resets.Add(reset);
        return (link.Token, reset);
    }
}

/// <summary>Who did what to whose link, for the event log (spec 0011, Req 6): ids only.</summary>
internal static class PasswordResetEvents
{
    public static BusinessEvent ByUser(BusinessEventType type, ICurrentPrincipal principal, PasswordReset reset, DateTimeOffset now) =>
        new(type, now, reset.OrganizationId, principal.UserId, $"user={reset.UserId} actor=user");

    public static BusinessEvent CreatedByOperator(PasswordReset reset, DateTimeOffset now) =>
        new(BusinessEventType.PasswordResetLinkCreated, now, reset.OrganizationId, UserId: null, $"user={reset.UserId} actor=operator");

    /// <summary>Nobody was signed in: the link's holder, taken for the user themselves.</summary>
    public static BusinessEvent Completed(PasswordReset reset, DateTimeOffset now) =>
        new(BusinessEventType.PasswordResetCompleted, now, reset.OrganizationId, UserId: null, $"user={reset.UserId} actor=self");
}
