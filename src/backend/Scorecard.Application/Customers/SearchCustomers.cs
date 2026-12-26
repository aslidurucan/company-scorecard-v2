using Mediator;
using Scorecard.Application.Common;
using Scorecard.Application.Customers.Contracts;
using Scorecard.Domain.Customers;
using Scorecard.Domain.Identity;

namespace Scorecard.Application.Customers;

/// <summary>The quote form's customer search (spec 0004, Req 3): whoever writes quotes sees every title.</summary>
[RequiresPermission(Permission.QuotesWrite)]
public sealed record SearchCustomersQuery(string? Text) : IQuery<IReadOnlyList<CustomerRef>>;

public sealed class SearchCustomersHandler(ICustomerCatalog customers) : IQueryHandler<SearchCustomersQuery, IReadOnlyList<CustomerRef>>
{
    public const int Limit = 10;

    public async ValueTask<IReadOnlyList<CustomerRef>> Handle(SearchCustomersQuery query, CancellationToken cancellationToken)
    {
        // No title is longer, and PostgreSQL has no NUL: such a text matches nothing.
        var text = query.Text ?? string.Empty;
        return text.Trim().Length > Customer.TitleMaxLength || text.Contains('\0', StringComparison.Ordinal)
            ? []
            : await customers.SearchAsync(text, Limit, cancellationToken);
    }
}
