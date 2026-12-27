namespace Scorecard.Application.Jobs.Contracts;

/// <summary>A job as other modules see one.</summary>
public sealed record JobRef(Guid Id, string Number);

/// <summary>Jobs &amp; Revenue's public contract (FD-3): the jobs of the session's organization.</summary>
public interface IJobDirectory
{
    /// <summary>Quote id → its job; a quote without one is left out.</summary>
    Task<IReadOnlyDictionary<Guid, JobRef>> OfQuotesAsync(IReadOnlyCollection<Guid> quoteIds, CancellationToken cancellationToken);
}
