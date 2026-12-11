using Microsoft.EntityFrameworkCore;
using Vfps.Data.Models;
using Vfps.Metrics;

namespace Vfps.Data;

/// <inheritdoc/>
public class PseudonymizationJobRepository(IDbContextFactory<PseudonymContext> contextFactory)
    : IPseudonymizationJobRepository
{
    /// <inheritdoc/>
    public async Task<PseudonymizationJob> CreateAsync(
        PseudonymizationJob job,
        CancellationToken cancellationToken
    )
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        context.Add(job);
        await context.SaveChangesAsync(cancellationToken);
        return job;
    }

    /// <inheritdoc/>
    public async Task<PseudonymizationJob?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context
            .PseudonymizationJobs.AsNoTracking()
            .FirstOrDefaultAsync(j => j.Id == id, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<PseudonymizationJob>> ListAsync(
        string? createdBy,
        CancellationToken cancellationToken
    )
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var query = context.PseudonymizationJobs.AsNoTracking().Where(j => j.DeletedAt == null);
        if (createdBy is not null)
        {
            query = query.Where(j => j.CreatedBy == createdBy);
        }

        return await query.OrderByDescending(j => j.CreatedAt).ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<PseudonymizationJob>> ListPageAsync(
        string? createdBy,
        PseudonymizationJobPageCursor? after,
        int take,
        CancellationToken cancellationToken
    )
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var query = context.PseudonymizationJobs.AsNoTracking().Where(j => j.DeletedAt == null);
        if (createdBy is not null)
        {
            query = query.Where(j => j.CreatedBy == createdBy);
        }

        if (!context.Database.IsSqlite())
        {
            if (after is not null)
            {
                query = query.Where(j =>
                    j.CreatedAt < after.CreatedAt
                    || (j.CreatedAt == after.CreatedAt && j.Id < after.Id)
                );
            }

            return await query
                .OrderByDescending(j => j.CreatedAt)
                .ThenByDescending(j => j.Id)
                .Take(take)
                .ToListAsync(cancellationToken);
        }

        // SQLite (unit tests only): its DateTimeOffset columns are stored through a string
        // converter (see PseudonymContext), so the comparison above isn't one it can be trusted to
        // translate faithfully - page in memory instead, the same as PseudonymRepository does.
        var all = await query.ToListAsync(cancellationToken);
        IEnumerable<PseudonymizationJob> ordered = all.OrderByDescending(j => j.CreatedAt)
            .ThenByDescending(j => j.Id);
        if (after is not null)
        {
            ordered = ordered.Where(j =>
                j.CreatedAt < after.CreatedAt || (j.CreatedAt == after.CreatedAt && j.Id < after.Id)
            );
        }

        return [.. ordered.Take(take)];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Guid>> FindStalledRunningJobIdsAsync(
        TimeSpan staleAfter,
        CancellationToken cancellationToken
    )
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var threshold = DateTimeOffset.UtcNow - staleAfter;

        return await context
            .PseudonymizationJobs.AsNoTracking()
            .Where(j =>
                j.Status == PseudonymizationJobStatus.Running && j.LastUpdatedAt < threshold
            )
            .Select(j => j.Id)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task UpdateProgressAsync(
        Guid id,
        CsvJobProgress progress,
        CancellationToken cancellationToken
    )
    {
        // A copy, not the reporter's live dictionary, which keeps growing as the job runs.
        var skippedRowCounts = new Dictionary<string, long>(progress.SkippedRowCounts);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await context
            .PseudonymizationJobs.Where(j => j.Id == id)
            .ExecuteUpdateAsync(
                s =>
                    s.SetProperty(j => j.BytesProcessed, progress.BytesProcessed)
                        .SetProperty(j => j.RowsProcessed, progress.RowsProcessed)
                        .SetProperty(j => j.BadDataRowCount, progress.BadDataRowCount)
                        .SetProperty(j => j.MissingValueCount, progress.MissingValueCount)
                        .SetProperty(j => j.UnresolvedValueCount, progress.UnresolvedValueCount)
                        .SetProperty(j => j.SkippedRowCounts, skippedRowCounts)
                        .SetProperty(j => j.LastUpdatedAt, DateTimeOffset.UtcNow),
                cancellationToken
            );
    }

    /// <inheritdoc/>
    public async Task<bool> UpdateProgressUnlessCancelledAsync(
        Guid id,
        CsvJobProgress progress,
        CancellationToken cancellationToken
    )
    {
        // A copy, not the reporter's live dictionary, which keeps growing as the job runs.
        var skippedRowCounts = new Dictionary<string, long>(progress.SkippedRowCounts);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var rowsAffected = await context
            .PseudonymizationJobs.Where(j =>
                j.Id == id && j.Status != PseudonymizationJobStatus.Cancelled
            )
            .ExecuteUpdateAsync(
                s =>
                    s.SetProperty(j => j.BytesProcessed, progress.BytesProcessed)
                        .SetProperty(j => j.RowsProcessed, progress.RowsProcessed)
                        .SetProperty(j => j.BadDataRowCount, progress.BadDataRowCount)
                        .SetProperty(j => j.MissingValueCount, progress.MissingValueCount)
                        .SetProperty(j => j.UnresolvedValueCount, progress.UnresolvedValueCount)
                        .SetProperty(j => j.SkippedRowCounts, skippedRowCounts)
                        .SetProperty(j => j.LastUpdatedAt, DateTimeOffset.UtcNow),
                cancellationToken
            );

        // Zero rows means the WHERE didn't match: the job was cancelled, or - only reachable if
        // something deleted it out from under its own runner, which DeleteFinishedAsync will not
        // do to a Running job - it is gone entirely. Both are "stop processing", so neither needs
        // telling apart here, and stopping is the right answer for a job that no longer exists
        // regardless.
        //
        // Only Cancelled is excluded, deliberately: the stall watchdog's Stalled verdict is a
        // heuristic that a still-healthy job is expected to overtake and complete through (see
        // StalledPseudonymizationJobWatchdogService), so it must not stop a live runner - exactly
        // as when this check was a separate read comparing against Cancelled alone.
        return rowsAffected > 0;
    }

    /// <inheritdoc/>
    public async Task UpdateStatusAsync(
        Guid id,
        PseudonymizationJobStatus status,
        string? errorMessage,
        CancellationToken cancellationToken
    )
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await context
            .PseudonymizationJobs.Where(j => j.Id == id)
            .ExecuteUpdateAsync(
                s =>
                    s.SetProperty(j => j.Status, status)
                        .SetProperty(j => j.ErrorMessage, errorMessage)
                        .SetProperty(j => j.LastUpdatedAt, DateTimeOffset.UtcNow),
                cancellationToken
            );
    }

    /// <inheritdoc/>
    public async Task<bool> MarkQueuedAsync(
        Guid id,
        long totalBytes,
        CancellationToken cancellationToken
    )
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var rowsAffected = await context
            .PseudonymizationJobs.Where(j =>
                j.Id == id && j.Status == PseudonymizationJobStatus.AwaitingUpload
            )
            .ExecuteUpdateAsync(
                s =>
                    s.SetProperty(j => j.Status, PseudonymizationJobStatus.Queued)
                        .SetProperty(j => j.TotalBytes, totalBytes)
                        .SetProperty(j => j.LastUpdatedAt, DateTimeOffset.UtcNow),
                cancellationToken
            );

        return rowsAffected > 0;
    }

    /// <inheritdoc/>
    public async Task<bool> MarkRunningAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var rowsAffected = await context
            .PseudonymizationJobs.Where(j =>
                j.Id == id
                && j.Status != PseudonymizationJobStatus.Cancelled
                && j.Status != PseudonymizationJobStatus.Completed
                && j.Status != PseudonymizationJobStatus.Failed
            )
            .ExecuteUpdateAsync(
                s =>
                    s.SetProperty(j => j.Status, PseudonymizationJobStatus.Running)
                        .SetProperty(j => j.ErrorMessage, (string?)null)
                        .SetProperty(j => j.LastUpdatedAt, DateTimeOffset.UtcNow),
                cancellationToken
            );

        return rowsAffected > 0;
    }

    /// <inheritdoc/>
    public async Task<bool> MarkStalledAsync(
        Guid id,
        TimeSpan staleAfter,
        string errorMessage,
        CancellationToken cancellationToken
    )
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var threshold = DateTimeOffset.UtcNow - staleAfter;

        var rowsAffected = await context
            .PseudonymizationJobs.Where(j =>
                j.Id == id
                && j.Status == PseudonymizationJobStatus.Running
                && j.LastUpdatedAt < threshold
            )
            .ExecuteUpdateAsync(
                s =>
                    s.SetProperty(j => j.Status, PseudonymizationJobStatus.Stalled)
                        .SetProperty(j => j.ErrorMessage, errorMessage)
                        .SetProperty(j => j.LastUpdatedAt, DateTimeOffset.UtcNow),
                cancellationToken
            );

        if (rowsAffected > 0)
        {
            BatchMetrics.RecordFinished(PseudonymizationJobStatus.Stalled);
        }

        return rowsAffected > 0;
    }

    /// <inheritdoc/>
    public async Task<bool> MarkCancelledAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var rowsAffected = await context
            .PseudonymizationJobs.Where(j =>
                j.Id == id
                && (
                    j.Status == PseudonymizationJobStatus.AwaitingUpload
                    || j.Status == PseudonymizationJobStatus.Queued
                    || j.Status == PseudonymizationJobStatus.Running
                )
            )
            .ExecuteUpdateAsync(
                s =>
                    s.SetProperty(j => j.Status, PseudonymizationJobStatus.Cancelled)
                        .SetProperty(j => j.ErrorMessage, (string?)null)
                        .SetProperty(j => j.LastUpdatedAt, DateTimeOffset.UtcNow),
                cancellationToken
            );

        if (rowsAffected > 0)
        {
            BatchMetrics.RecordFinished(PseudonymizationJobStatus.Cancelled);
        }

        return rowsAffected > 0;
    }

    /// <inheritdoc/>
    public async Task SetHangfireJobIdAsync(
        Guid id,
        string hangfireJobId,
        CancellationToken cancellationToken
    )
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await context
            .PseudonymizationJobs.Where(j => j.Id == id)
            .ExecuteUpdateAsync(
                s =>
                    s.SetProperty(j => j.HangfireJobId, hangfireJobId)
                        .SetProperty(j => j.LastUpdatedAt, DateTimeOffset.UtcNow),
                cancellationToken
            );
    }

    /// <inheritdoc/>
    public async Task<bool> CompleteAsync(
        Guid id,
        string outputObjectKey,
        long rowsProcessed,
        CancellationToken cancellationToken
    )
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var rowsAffected = await context
            .PseudonymizationJobs.Where(j =>
                j.Id == id && j.Status == PseudonymizationJobStatus.Running
            )
            .ExecuteUpdateAsync(
                s =>
                    s.SetProperty(j => j.Status, PseudonymizationJobStatus.Completed)
                        .SetProperty(j => j.OutputObjectKey, outputObjectKey)
                        .SetProperty(j => j.RowsProcessed, rowsProcessed)
                        .SetProperty(j => j.LastUpdatedAt, DateTimeOffset.UtcNow),
                cancellationToken
            );

        if (rowsAffected > 0)
        {
            BatchMetrics.RecordFinished(PseudonymizationJobStatus.Completed);
        }

        return rowsAffected > 0;
    }

    private static readonly PseudonymizationJobStatus[] FinishedStatuses =
    [
        PseudonymizationJobStatus.Completed,
        PseudonymizationJobStatus.Failed,
        PseudonymizationJobStatus.Cancelled,
        PseudonymizationJobStatus.Stalled,
    ];

    /// <inheritdoc/>
    public async Task<int> DeleteFinishedAsync(
        string? createdBy,
        string deletedBy,
        CancellationToken cancellationToken
    )
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        IQueryable<PseudonymizationJob> query = context.PseudonymizationJobs;
        if (createdBy is not null)
        {
            query = query.Where(j => j.CreatedBy == createdBy);
        }

        return await MarkDeletedAsync(query, deletedBy, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<bool> DeleteIfFinishedAsync(
        Guid id,
        string deletedBy,
        CancellationToken cancellationToken
    )
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await MarkDeletedAsync(
                context.PseudonymizationJobs.Where(j => j.Id == id),
                deletedBy,
                cancellationToken
            ) > 0;
    }

    // The one UPDATE both deletes go through, re-checking "finished and not deleted yet" inside
    // it rather than trusting the caller's earlier read.
    private static Task<int> MarkDeletedAsync(
        IQueryable<PseudonymizationJob> jobs,
        string deletedBy,
        CancellationToken cancellationToken
    )
    {
        var now = DateTimeOffset.UtcNow;
        return jobs.Where(j => j.DeletedAt == null && FinishedStatuses.Contains(j.Status))
            .ExecuteUpdateAsync(
                s =>
                    s.SetProperty(j => j.DeletedAt, now)
                        .SetProperty(j => j.DeletedBy, deletedBy)
                        // Can quote the input that made the batch fail; the record that stays
                        // behind is about the batch, not its data.
                        .SetProperty(j => j.ErrorMessage, (string?)null)
                        .SetProperty(j => j.LastUpdatedAt, now),
                cancellationToken
            );
    }

    /// <inheritdoc/>
    public async Task<BatchMetricsSnapshot> GetMetricsSnapshotAsync(
        CancellationToken cancellationToken
    )
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        // Deleted batches are left out, as they were when deleting removed the row: these
        // gauges describe the batches people can still see.
        var counts = await context
            .PseudonymizationJobs.Where(j => j.DeletedAt == null)
            .GroupBy(j => j.Status)
            .Select(g => new { Status = g.Key, Count = g.LongCount() })
            .ToDictionaryAsync(g => g.Status, g => g.Count, cancellationToken);

        // Minimum taken in memory: queued jobs are few, and SQLite (unit tests) can't aggregate the
        // DateTimeOffset column it stores through a string converter.
        var queuedSince = await context
            .PseudonymizationJobs.Where(j => j.Status == PseudonymizationJobStatus.Queued)
            .Select(j => j.LastUpdatedAt)
            .ToListAsync(cancellationToken);

        return new BatchMetricsSnapshot(counts, queuedSince.Count == 0 ? null : queuedSince.Min());
    }
}
