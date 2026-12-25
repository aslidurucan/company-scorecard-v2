using System.Globalization;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Application.Identity.Contracts;
using Scorecard.Domain.Identity;

namespace Scorecard.Application.Identity;

/// <summary>A row of Ayarlar → Kullanıcılar (spec 0003, Req 6).</summary>
public sealed record UserSummaryDto(Guid Id, string Name, string Email, string Role);

public sealed record UserDetailDto(Guid Id, string Name, string Email, string Role, string OrganizationName);

/// <summary>The organization's users: role order (Sahip, Satış, Finans, Görüntüleyici), then name in Turkish order.</summary>
[RequiresPermission(Permission.UsersRead)]
public sealed record ListUsersQuery : IQuery<IReadOnlyList<UserSummaryDto>>;

/// <summary>One user of the organization. Another organization's, a missing or a malformed id: the same not-found.</summary>
[RequiresPermission(Permission.UsersRead)]
public sealed record GetUserQuery(string Id) : IQuery<UserDetailDto>, ITargetsRecord
{
    public string? RecordId => Id;
}

public sealed class ListUsersHandler(IUserDirectory users) : IQueryHandler<ListUsersQuery, IReadOnlyList<UserSummaryDto>>
{
    private static readonly StringComparer TurkishOrder = StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), CompareOptions.None);

    public async ValueTask<IReadOnlyList<UserSummaryDto>> Handle(ListUsersQuery query, CancellationToken cancellationToken)
    {
        // At most 10 users per organization (docs/domain.md): sorted in memory, culture-aware.
        var list = await users.ListAsync(cancellationToken);
        return [.. list
            .OrderBy(user => user.Role)
            .ThenBy(user => user.DisplayName, TurkishOrder)
            .Select(user => new UserSummaryDto(user.Id, user.DisplayName, user.Email, user.Role.DisplayName()))];
    }
}

public sealed class GetUserHandler(IUserDirectory users, IOrganizationDirectory organizations) : IQueryHandler<GetUserQuery, UserDetailDto>
{
    public async ValueTask<UserDetailDto> Handle(GetUserQuery query, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(query.Id, out var id))
        {
            throw new NotFoundException("user", query.Id);
        }

        var user = await users.FindAsync(id, cancellationToken) ?? throw new NotFoundException("user", query.Id);
        var organizationName = await organizations.GetNameAsync(user.OrganizationId, cancellationToken) ?? string.Empty;
        return new UserDetailDto(user.Id, user.DisplayName, user.Email, user.Role.DisplayName(), organizationName);
    }
}
