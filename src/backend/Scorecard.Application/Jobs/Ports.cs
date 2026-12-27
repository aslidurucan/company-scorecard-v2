using Scorecard.Domain.Jobs;

namespace Scorecard.Application.Jobs;

/// <summary>A job with what the list says about its plan.</summary>
public sealed record JobRow(Job Job, int LineCount);

/// <summary>Jobs of the session's organization; every role that reads jobs sees all of them (spec 0006, Req 7).</summary>
public interface IJobStore
{
    /// <summary>Newest first, by number.</summary>
    /// <param name="before">Only jobs with a lower sequence.</param>
    Task<IReadOnlyList<JobRow>> ListAsync(int? before, int take, CancellationToken cancellationToken);

    Task<int> CountAsync(CancellationToken cancellationToken);

    Task<Job?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>In month order.</summary>
    Task<IReadOnlyList<RevenueLine>> LinesAsync(Guid jobId, CancellationToken cancellationToken);

    /// <summary>The organization's next number; two requests at once are told apart by the unique index.</summary>
    Task<int> NextSequenceAsync(CancellationToken cancellationToken);

    void Add(Job job, IReadOnlyList<RevenueLine> lines);
}
