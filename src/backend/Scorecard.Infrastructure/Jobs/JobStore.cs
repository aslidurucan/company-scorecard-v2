using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Jobs;
using Scorecard.Application.Jobs.Contracts;
using Scorecard.Domain.Jobs;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.Jobs;

/// <summary>Jobs and their revenue lines; the organization filter is the context's (ADR-0004).</summary>
public sealed class JobStore(ScorecardDbContext db) : IJobStore, IJobDirectory
{
    public async Task<IReadOnlyList<JobRow>> ListAsync(int? before, int take, CancellationToken cancellationToken)
    {
        var jobs = before is { } sequence ? db.Jobs.Where(job => job.Sequence < sequence) : db.Jobs;
        var rows = await jobs.AsNoTracking()
            .OrderByDescending(job => job.Sequence)
            .Take(take)
            .Select(job => new { Job = job, LineCount = db.RevenueLines.Count(line => line.JobId == job.Id) })
            .ToListAsync(cancellationToken);
        return [.. rows.Select(row => new JobRow(row.Job, row.LineCount))];
    }

    public Task<int> CountAsync(CancellationToken cancellationToken) => db.Jobs.CountAsync(cancellationToken);

    public Task<Job?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Jobs.AsNoTracking().SingleOrDefaultAsync(job => job.Id == id, cancellationToken);

    public async Task<IReadOnlyList<RevenueLine>> LinesAsync(Guid jobId, CancellationToken cancellationToken) =>
        await db.RevenueLines.AsNoTracking()
            .Where(line => line.JobId == jobId)
            .OrderBy(line => line.Period)
            .ToListAsync(cancellationToken);

    public async Task<int> NextSequenceAsync(CancellationToken cancellationToken) =>
        (await db.Jobs.MaxAsync(job => (int?)job.Sequence, cancellationToken) ?? 0) + 1;

    public void Add(Job job, IReadOnlyList<RevenueLine> lines)
    {
        db.Jobs.Add(job);
        db.RevenueLines.AddRange(lines);
    }

    public async Task<IReadOnlyDictionary<Guid, JobRef>> OfQuotesAsync(IReadOnlyCollection<Guid> quoteIds, CancellationToken cancellationToken)
    {
        var jobs = await db.Jobs.AsNoTracking()
            .Where(job => quoteIds.Contains(job.QuoteId))
            .Select(job => new { job.QuoteId, job.Id, job.Sequence })
            .ToListAsync(cancellationToken);
        return jobs.ToDictionary(job => job.QuoteId, job => new JobRef(job.Id, Job.NumberOf(job.Sequence)));
    }
}
