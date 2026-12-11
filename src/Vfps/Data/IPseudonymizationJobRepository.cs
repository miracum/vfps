using Vfps.Data.Models;

namespace Vfps.Data;

/// <summary>
/// Store and retrieve CSV pseudonymization jobs.
/// </summary>
public interface IPseudonymizationJobRepository
{
    Task<PseudonymizationJob> CreateAsync(
        PseudonymizationJob job,
        CancellationToken cancellationToken
    );

    Task<PseudonymizationJob?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Lists jobs created by <paramref name="createdBy"/>, or every job when
    /// <paramref name="createdBy"/> is null (admin callers see all jobs - see
    /// <see cref="AppServices.IPseudonymizationJobAppService"/>).
    /// </summary>
    Task<IReadOnlyList<PseudonymizationJob>> ListAsync(
        string? createdBy,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// One page of <see cref="ListAsync"/>'s ordering (newest first, ties broken by id, descending):
    /// up to <paramref name="take"/> jobs that come strictly after <paramref name="after"/>, or from
    /// the start when it is null. Keyset rather than offset, so a job created while a client pages
    /// through neither shifts a later page nor repeats an earlier one.
    /// </summary>
    Task<IReadOnlyList<PseudonymizationJob>> ListPageAsync(
        string? createdBy,
        PseudonymizationJobPageCursor? after,
        int take,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// IDs of jobs stuck in <see cref="PseudonymizationJobStatus.Running"/> with no progress
    /// update in over <paramref name="staleAfter"/> - see
    /// <see cref="CsvProcessing.StalledPseudonymizationJobWatchdogService"/>, the only caller.
    /// A healthy running job's LastUpdatedAt moves at least every ~2s/200 rows (see
    /// CsvPseudonymizationJobRunner's ProgressUpdateInterval/ProgressUpdateRowInterval), so this
    /// only ever finds jobs whose runner crashed, was killed, or exhausted every retry against an
    /// extended database outage without ever getting to record its own failure.
    /// </summary>
    Task<IReadOnlyList<Guid>> FindStalledRunningJobIdsAsync(
        TimeSpan staleAfter,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Bulk-updates progress counters without loading/tracking the entity - called frequently
    /// from the job runner, so avoiding EF change-tracking overhead matters here.
    /// </summary>
    Task UpdateProgressAsync(Guid id, CsvJobProgress progress, CancellationToken cancellationToken);

    /// <summary>
    /// <see cref="UpdateProgressAsync"/>, plus the "has this job been cancelled" answer the
    /// runner needs on the very same cadence - in one round trip rather than an update followed
    /// by a separate read.
    ///
    /// The two fold together because the answer is already implicit in the update: the statement
    /// simply declines to match a cancelled job, so a row count of zero *is* the cancellation
    /// signal and no status has to be read back. That halves the database round trips spent on
    /// progress bookkeeping, which is the part of a CSV job whose cost scales with round-trip
    /// latency rather than with rows - on a pseudonymize job at the default batch size it was
    /// issuing ten round trips per thousand rows against the one the actual upsert costs.
    /// </summary>
    /// <returns>
    /// false if the job has been cancelled (or no longer exists) and processing should stop, true
    /// if it should continue.
    /// </returns>
    Task<bool> UpdateProgressUnlessCancelledAsync(
        Guid id,
        CsvJobProgress progress,
        CancellationToken cancellationToken
    );

    Task UpdateStatusAsync(
        Guid id,
        PseudonymizationJobStatus status,
        string? errorMessage,
        CancellationToken cancellationToken
    );

    // The Mark* transitions below, and CompleteAsync, are conditional on the job's current status
    // inside the UPDATE itself rather than on a status read beforehand. Several actors write a
    // job's status - the runner, a user's Cancel click, the upload-complete endpoint and the stall
    // watchdog - and they can all be on different replicas, so a read-then-write lets whichever
    // writes last silently overwrite a transition that landed in between (a Cancelled or
    // Completed job flipped to Stalled, say). A predicate in the UPDATE is evaluated against the
    // row as it is at write time, so a transition the job no longer qualifies for simply matches
    // nothing.

    /// <summary>
    /// Transitions a job from AwaitingUpload to Queued once its input file is confirmed present.
    /// </summary>
    /// <returns>
    /// false if the job was no longer awaiting its upload - most likely a duplicate
    /// upload-complete request that already queued it - in which case it must not be enqueued
    /// again.
    /// </returns>
    Task<bool> MarkQueuedAsync(Guid id, long totalBytes, CancellationToken cancellationToken);

    /// <summary>
    /// Transitions a job to Running, unless it has reached Cancelled, Completed or Failed. Stalled
    /// is deliberately allowed - see <see cref="CsvProcessing.CsvPseudonymizationJobRunner"/> for
    /// why a re-dispatched Stalled job must still be processable.
    /// </summary>
    /// <returns>false if the job is in one of those terminal states and must not be processed.</returns>
    Task<bool> MarkRunningAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Transitions a job from Running to Stalled, but only if it is still Running and has still
    /// had no progress update in over <paramref name="staleAfter"/> at the moment of the write -
    /// a job that progressed, completed or was cancelled since
    /// <see cref="FindStalledRunningJobIdsAsync"/> found it is left alone.
    /// </summary>
    /// <returns>
    /// false if the job no longer qualified - including because another replica's watchdog marked
    /// it first.
    /// </returns>
    Task<bool> MarkStalledAsync(
        Guid id,
        TimeSpan staleAfter,
        string errorMessage,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Transitions a job to Cancelled from AwaitingUpload, Queued or Running. A job that has
    /// already finished - including one marked Stalled - is left alone.
    /// </summary>
    /// <returns>false if the job had already finished by the time of the write.</returns>
    Task<bool> MarkCancelledAsync(Guid id, CancellationToken cancellationToken);

    Task SetHangfireJobIdAsync(Guid id, string hangfireJobId, CancellationToken cancellationToken);

    /// <summary>
    /// Transitions a job from Running to Completed. A job cancelled, failed or marked Stalled
    /// while its last chunk was still being processed keeps that status instead.
    /// </summary>
    /// <returns>false if the job was no longer Running.</returns>
    Task<bool> CompleteAsync(
        Guid id,
        string outputObjectKey,
        long rowsProcessed,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Deletes every job in a terminal state (Completed, Failed, Cancelled, Stalled) - Running/Queued/
    /// AwaitingUpload jobs are never touched, so an in-progress job can't be deleted out from
    /// under its own runner. Scoped to <paramref name="createdBy"/>, or every such job when null
    /// (admin callers - see <see cref="AppServices.IPseudonymizationJobAppService"/>).
    /// A soft delete (see <see cref="PseudonymizationJob.DeletedAt"/>): marks the jobs deleted by
    /// <paramref name="deletedBy"/> and clears their error messages. Returns how many it deleted.
    /// </summary>
    Task<int> DeleteFinishedAsync(
        string? createdBy,
        string deletedBy,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Deletes the job <paramref name="id"/> if, and only if, it is in a terminal state and not
    /// deleted already - the single-job counterpart of <see cref="DeleteFinishedAsync"/>,
    /// conditional inside the UPDATE itself for the same reason the Mark* transitions are.
    /// Returns whether it was deleted.
    /// </summary>
    Task<bool> DeleteIfFinishedAsync(
        Guid id,
        string deletedBy,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// How many jobs are in each status, and since when the longest-queued one has been waiting -
    /// what <see cref="Metrics.BatchMetrics"/> reports.
    /// </summary>
    Task<Metrics.BatchMetricsSnapshot> GetMetricsSnapshotAsync(CancellationToken cancellationToken);
}

/// <summary>
/// The position of the last job of a <see cref="IPseudonymizationJobRepository.ListPageAsync"/>
/// page.
/// </summary>
public record PseudonymizationJobPageCursor(DateTimeOffset CreatedAt, Guid Id);

/// <summary>
/// Everything a CSV job reports on each progress check-in, as one value so a new counter is a new
/// property here rather than another parameter threaded through the repository and every test
/// that fakes it.
/// </summary>
/// <param name="BytesProcessed">How much of the input file has been read.</param>
/// <param name="RowsProcessed">Rows written to the output so far.</param>
/// <param name="BadDataRowCount">See <see cref="Models.PseudonymizationJob.BadDataRowCount"/>.</param>
/// <param name="MissingValueCount">See <see cref="Models.PseudonymizationJob.MissingValueCount"/>.</param>
/// <param name="UnresolvedValueCount">
/// See <see cref="Models.PseudonymizationJob.UnresolvedValueCount"/>.
/// </param>
/// <param name="SkippedRowCounts">
/// Rows left out of the result, keyed by the status the job's report gives them - see
/// <see cref="Models.PseudonymizationJob.SkippedRowCounts"/>.
/// </param>
public sealed record CsvJobProgress(
    long BytesProcessed,
    long RowsProcessed,
    long BadDataRowCount,
    long MissingValueCount,
    long UnresolvedValueCount,
    IReadOnlyDictionary<string, long> SkippedRowCounts
);
