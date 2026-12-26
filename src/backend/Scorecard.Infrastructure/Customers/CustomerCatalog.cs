using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Common;
using Scorecard.Application.Customers.Contracts;
using Scorecard.Domain.Customers;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.Customers;

public sealed class CustomerCatalog(ScorecardDbContext db, ITenantContext tenant) : ICustomerCatalog
{
    public Task<CustomerRef?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Customers.AsNoTracking()
            .Where(customer => customer.Id == id)
            .Select(customer => new CustomerRef(customer.Id, customer.Title))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<CustomerRef> FindOrAddAsync(string title, CancellationToken cancellationToken)
    {
        var normalized = Customer.Normalize(title);
        var customer = await db.Customers.SingleOrDefaultAsync(c => c.NormalizedTitle == normalized, cancellationToken);
        if (customer is null)
        {
            // Two requests at once: the unique index refuses the second, which then runs again and finds it.
            customer = Customer.Create(tenant.OrganizationId, title);
            db.Customers.Add(customer);
        }

        return new CustomerRef(customer.Id, customer.Title);
    }

    public async Task<IReadOnlyDictionary<Guid, string>> TitlesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        await db.Customers.AsNoTracking()
            .Where(customer => ids.Contains(customer.Id))
            .ToDictionaryAsync(customer => customer.Id, customer => customer.Title, cancellationToken);

    public async Task<IReadOnlyList<CustomerRef>> SearchAsync(string text, int limit, CancellationToken cancellationToken)
    {
        var normalized = Customer.Normalize(text);
        return await db.Customers.AsNoTracking()
            .Where(customer => customer.NormalizedTitle.Contains(normalized))
            .OrderBy(customer => customer.NormalizedTitle)
            .Take(limit)
            .Select(customer => new CustomerRef(customer.Id, customer.Title))
            .ToListAsync(cancellationToken);
    }
}
