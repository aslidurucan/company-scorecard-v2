namespace Scorecard.Application.Customers.Contracts;

public sealed record CustomerRef(Guid Id, string Title);

/// <summary>The Customers module's public contract (FD-3). Everything is within the session's organization.</summary>
public interface ICustomerCatalog
{
    /// <summary>Null when the organization has no such customer, whether another one has it or not.</summary>
    Task<CustomerRef?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// The customer of that title (spec 0004, Req 3: case and spaces aside), or a new one staged in the current unit
    /// of work; it does not save.
    /// </summary>
    Task<CustomerRef> FindOrAddAsync(string title, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, string>> TitlesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Titles containing <paramref name="text"/> by Turkish letter rules, in title order.</summary>
    Task<IReadOnlyList<CustomerRef>> SearchAsync(string text, int limit, CancellationToken cancellationToken);
}
