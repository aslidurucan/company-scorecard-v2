using System.Globalization;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Application.Identity.Contracts;
using Scorecard.Domain.Identity;

namespace Scorecard.Application.Identity;

/// <summary>A row of Ayarlar → Kullanıcılar (spec 0003, Req 6): a user, or a pending invitation (spec 0008, Req 2).</summary>
/// <param name="Id">The user's id, or the invitation's when <paramref name="Status"/> is invited or invite-expired.</param>
/// <param name="Status">One of <see cref="UserStatus"/>.</param>
public sealed record UserSummaryDto(Guid Id, string Name, string Email, string Role, string Status);

public static class UserStatus
{
    public const string Active = "active";

    /// <summary>Cannot sign in until an owner enables them again (spec 0009, Req 2).</summary>
    public const string Disabled = "disabled";

    public const string Invited = "invited";
    public const string InviteExpired = "invite-expired";

    public static string Of(User user) => user.IsActive ? Active : Disabled;

    public static string Of(Invitation invitation, DateTimeOffset now) => invitation.IsValid(now) ? Invited : InviteExpired;
}

/// <param name="Status"><see cref="UserStatus.Active"/> or <see cref="UserStatus.Disabled"/>.</param>
/// <param name="Version">Sent back with a change: an older one is refused (spec 0009, Req 5).</param>
/// <param name="RoleCode">The role as a change takes it.</param>
/// <param name="IsSelf">The session's own user: no one changes their own role or access (spec 0009, Req 3).</param>
/// <param name="PasswordReset">Their pending password link (spec 0011, Req 1); null: none, or it has expired.</param>
public sealed record UserDetailDto(
    Guid Id, string Name, string Email, string Role, string OrganizationName, string Status, int Version, string RoleCode, bool IsSelf,
    PendingPasswordResetDto? PasswordReset)
{
    public static UserDetailDto Of(User user, string organizationName, Guid sessionUserId, PendingPasswordResetDto? passwordReset) => new(
        user.Id, user.DisplayName, user.Email, user.Role.DisplayName(), organizationName,
        UserStatus.Of(user), user.Version, user.Role.Code(), user.Id == sessionUserId, passwordReset);
}

/// <summary>The organization's users and pending invitations: role order (Sahip, Satış, Finans, Görüntüleyici), then name in Turkish order.</summary>
[RequiresPermission(Permission.UsersRead)]
public sealed record ListUsersQuery : IQuery<IReadOnlyList<UserSummaryDto>>;

/// <summary>One user of the organization. Another organization's, a missing or a malformed id: the same not-found.</summary>
[RequiresPermission(Permission.UsersRead)]
public sealed record GetUserQuery(string Id) : IQuery<UserDetailDto>, ITargetsRecord
{
    public string? RecordId => Id;
}

public sealed class ListUsersHandler(IUserDirectory users, IInvitationStore invitations, TimeProvider clock) : IQueryHandler<ListUsersQuery, IReadOnlyList<UserSummaryDto>>
{
    private static readonly StringComparer TurkishOrder = StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), CompareOptions.None);

    public async ValueTask<IReadOnlyList<UserSummaryDto>> Handle(ListUsersQuery query, CancellationToken cancellationToken)
    {
        // The invitations first: a person accepting meanwhile is in both lists, never in neither, and shown as the user.
        var now = clock.GetUtcNow();
        var invited = await invitations.ListAsync(cancellationToken);
        var members = await users.ListAsync(cancellationToken);
        var emails = members.Select(user => user.Email).ToHashSet(StringComparer.Ordinal);

        // At most 10 users per organization (docs/domain.md): sorted in memory, culture-aware.
        return [.. members.Select(user => (user.Id, user.DisplayName, user.Email, user.Role, Status: UserStatus.Of(user)))
            .Concat(invited.Where(invitation => !emails.Contains(invitation.Email))
                .Select(invitation => (invitation.Id, invitation.DisplayName, invitation.Email, invitation.Role, Status: UserStatus.Of(invitation, now))))
            .OrderBy(row => row.Role)
            .ThenBy(row => row.DisplayName, TurkishOrder)
            .Select(row => new UserSummaryDto(row.Id, row.DisplayName, row.Email, row.Role.DisplayName(), row.Status))];
    }
}

public sealed class GetUserHandler(
    ICurrentPrincipal principal, TimeProvider clock, IUserDirectory users, IPasswordResetStore resets, IOrganizationDirectory organizations)
    : IQueryHandler<GetUserQuery, UserDetailDto>
{
    public async ValueTask<UserDetailDto> Handle(GetUserQuery query, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(query.Id, out var id))
        {
            throw new NotFoundException("user", query.Id);
        }

        var user = await users.FindAsync(id, cancellationToken) ?? throw new NotFoundException("user", query.Id);
        var organizationName = await organizations.GetNameAsync(user.OrganizationId, cancellationToken) ?? string.Empty;
        var reset = await resets.FindAsync(user.Id, cancellationToken);
        return UserDetailDto.Of(user, organizationName, principal.UserId, PendingPasswordResetDto.Of(reset, clock.GetUtcNow()));
    }
}
