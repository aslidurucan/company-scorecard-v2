using Mediator;
using Scorecard.Application.Common;
using Scorecard.Application.Identity.Contracts;
using Scorecard.Domain.Identity;

namespace Scorecard.Application.Quotes;

/// <summary>Whom the session may choose as owner, and whom it may filter by: two different lists (spec 0004, Req 4 and 8).</summary>
[RequiresPermission(Permission.QuotesRead)]
public sealed record ListQuoteOwnersQuery : IQuery<QuoteOwnersDto>;

public sealed record QuoteOwnerDto(Guid Id, string Name);

/// <param name="Selectable">The user themself first: the form's default (Req 4).</param>
public sealed record QuoteOwnersDto(IReadOnlyList<QuoteOwnerDto> Selectable, IReadOnlyList<QuoteOwnerDto> Filter);

public sealed class ListQuoteOwnersHandler(ICurrentPrincipal principal, IQuoteStore quotes, IOrganizationMembers members)
    : IQueryHandler<ListQuoteOwnersQuery, QuoteOwnersDto>
{
    public async ValueTask<QuoteOwnersDto> Handle(ListQuoteOwnersQuery query, CancellationToken cancellationToken)
    {
        var access = QuoteAccess.For(principal);
        var all = await members.ListAsync(cancellationToken);
        var owners = await quotes.OwnerIdsAsync(access, cancellationToken);
        return new QuoteOwnersDto(Dto([.. access.SelectableOwners(all).OrderByDescending(member => member.Id == access.UserId)]), Dto(access.FilterOwners(all, owners)));
    }

    private static IReadOnlyList<QuoteOwnerDto> Dto(IReadOnlyList<OrganizationMember> list) =>
        [.. list.Select(member => new QuoteOwnerDto(member.Id, member.Label))];
}
