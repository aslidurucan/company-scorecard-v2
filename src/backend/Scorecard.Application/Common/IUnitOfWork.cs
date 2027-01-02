using Scorecard.Domain.Common;

namespace Scorecard.Application.Common;

/// <summary>
/// One database transaction: a state change and its EventLog entry are written together or not at all
/// (docs/architecture.md, Communication rules).
/// </summary>
public interface IUnitOfWork
{
    /// <summary>Runs <paramref name="work"/> in a transaction, saves what it staged and commits.</summary>
    Task ExecuteInTransactionAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken);

    /// <summary>
    /// Runs <paramref name="work"/> in one transaction. A failed result rolls everything back. Another request taking
    /// the same quote number, job number, customer title or e-mail first makes the whole work run again from a clean start, at most 20
    /// times (then it throws: 503); so the work must read everything it needs itself. A record changed or deleted meanwhile
    /// is never retried, nor a second job for one quote or a second password link for one user: the result is <see cref="Error.Conflict"/>.
    /// </summary>
    Task<Result<T>> ExecuteWithRetryAsync<T>(Func<CancellationToken, Task<Result<T>>> work, CancellationToken cancellationToken);

    /// <summary>
    /// Writes what is staged so far, inside the running transaction: the quote's row goes first and takes the lock,
    /// its revision is changed or added only after (plan 0004, A-1).
    /// </summary>
    Task SaveAsync(CancellationToken cancellationToken);
}
