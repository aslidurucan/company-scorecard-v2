namespace Scorecard.Application.Common;

/// <summary>
/// One database transaction: a state change and its EventLog entry are written together or not at all
/// (docs/architecture.md, Communication rules).
/// </summary>
public interface IUnitOfWork
{
    /// <summary>Runs <paramref name="work"/> in a transaction, saves what it staged and commits.</summary>
    Task ExecuteInTransactionAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken);
}
