using System.Security.Claims;
using Vfps.CsvProcessing;
using Vfps.Data.Models;

namespace Vfps.AppServices;

/// <summary>
/// CSV pseudonymization job operations shared by Blazor Server components and the presigned
/// upload/download flow. Job input/output bytes never pass through this service or Kestrel -
/// see <see cref="CsvProcessing.CsvPseudonymizationJobRunner"/> for the actual S3-to-S3 pipeline.
/// </summary>
public interface IPseudonymizationJobAppService
{
    /// <summary>
    /// Creates a job record (status <see cref="PseudonymizationJobStatus.AwaitingUpload"/>) and
    /// returns a presigned S3 PUT URL for the caller to upload the input file to directly.
    /// Requires write access (Pseudonymize) or reverse-lookup access (Depseudonymize) - see
    /// <see cref="CreateCsvJobRequest.Direction"/> - to every namespace referenced in
    /// <paramref name="request"/>'s column mappings.
    /// </summary>
    Task<(PseudonymizationJob Job, PresignedUrl Upload)> CreateJobAsync(
        CreateCsvJobRequest request,
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Creates an already-queued <see cref="PseudonymizationJobDirection.Export"/> job for
    /// <paramref name="request"/>'s namespace and enqueues it immediately - unlike every other
    /// direction, there is no input file to wait for, so it skips
    /// <see cref="PseudonymizationJobStatus.AwaitingUpload"/> and
    /// <see cref="MarkUploadCompleteAsync"/> entirely and no upload URL is issued. Requires
    /// reverse-lookup access to the namespace: the output is its original values, in bulk.
    /// </summary>
    Task<PseudonymizationJob> CreateExportJobAsync(
        CreateCsvExportJobRequest request,
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Called once the caller's browser-to-S3 PUT resolves. Verifies the object actually exists
    /// (a HEAD request - the PUT response alone isn't trusted) before transitioning the job to
    /// Queued and enqueueing the Hangfire processing job.
    /// </summary>
    Task MarkUploadCompleteAsync(
        Guid jobId,
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Requires the caller to be the job's creator, or an admin, and to still hold the access
    /// every namespace the job touches demands - re-checked here rather than trusted from when
    /// the job was created, since a grant can be revoked in between.
    /// </summary>
    Task<PseudonymizationJob> GetAsync(
        Guid jobId,
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// <see cref="GetAsync"/> for a client polling a job it is uploading the input of: a job
    /// still <see cref="PseudonymizationJobStatus.AwaitingUpload"/> whose input object has since
    /// appeared is queued first, exactly as <see cref="MarkUploadCompleteAsync"/> would, and the
    /// job is returned as it is afterwards. A job whose input hasn't arrived yet is returned
    /// unchanged rather than treated as an error - unlike MarkUploadCompleteAsync, the caller
    /// isn't claiming the upload is done, only asking.
    ///
    /// What lets the API do without a separate "upload finished" call: object storage only makes
    /// an object visible once its upload has completed, so its presence alone proves it is whole.
    /// </summary>
    Task<PseudonymizationJob> PollAsync(
        Guid jobId,
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    );

    /// <summary>Lists the caller's own jobs, or every job for admins.</summary>
    Task<IReadOnlyList<PseudonymizationJob>> ListAsync(
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// One page of <see cref="ListAsync"/>, newest first. <paramref name="pageToken"/> is the
    /// <see cref="PseudonymizationJobPage.NextPageToken"/> of the previous page, or null/empty for
    /// the first one; a <paramref name="pageSize"/> of 0 or less picks a default. Throws
    /// <see cref="InvalidArgumentException"/> for a token this service did not issue.
    /// </summary>
    Task<PseudonymizationJobPage> ListPageAsync(
        ClaimsPrincipal user,
        int pageSize,
        string? pageToken,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Best-effort cancellation: removes the job from Hangfire's queue if it hasn't started yet,
    /// and flips a status flag the running job runner cooperatively checks between rows. Requires
    /// the caller to be the job's creator, or an admin. Returns the job as it is afterwards -
    /// without re-checking namespace access, like <see cref="ListAsync"/>: stopping your own job
    /// must keep working after a grant was revoked, and its row reveals no data.
    /// </summary>
    Task<PseudonymizationJob> CancelAsync(
        Guid jobId,
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Presigned S3 GET URL for a completed job's output file. Requires the caller to be the
    /// job's creator, or an admin, and to still hold the access the job's namespaces demand -
    /// for a de-pseudonymization job the output is the original values, and it outlives the job
    /// run by the bucket's retention period.
    /// </summary>
    Task<PresignedUrl> GetDownloadUrlAsync(
        Guid jobId,
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Deletes every job of the caller's own in a terminal state (Completed, Failed, Cancelled,
    /// Stalled), or every such job for admins - matching <see cref="ListAsync"/>'s own scoping.
    /// A soft delete: the jobs disappear from every list and can no longer be fetched, cancelled
    /// or downloaded, but stay readable through <see cref="GetDetailsAsync"/> as a record of where
    /// their pseudonyms came from (see <see cref="PseudonymizationJob.DeletedAt"/>).
    /// Their input and output objects in S3 are left alone; the bucket's own retention/lifecycle
    /// rule (see <see cref="CsvProcessing.S3BucketConfigurationBackgroundService"/>) expires
    /// those independently of whether a DB row still references them. Returns the number of jobs
    /// deleted.
    /// </summary>
    Task<int> ClearFinishedAsync(ClaimsPrincipal user, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes a single job in a terminal state - the one-job counterpart of
    /// <see cref="ClearFinishedAsync"/>, leaving its S3 objects to the retention rule just the
    /// same. Requires the caller to be the job's creator, or an admin. Throws
    /// <see cref="PseudonymizationJobStateException"/> for a job that is still awaiting its upload,
    /// queued or running: deleting it would orphan a Hangfire job processing a row that no
    /// longer exists, so it must be cancelled first.
    /// </summary>
    Task DeleteAsync(Guid jobId, ClaimsPrincipal user, CancellationToken cancellationToken);

    /// <summary>
    /// A read-only view of one batch, deleted or not - what the batch page shows. The batch's
    /// creator and admins get <see cref="BatchDetails.Full"/>. Anyone else gets the summary only,
    /// and only with read access to a namespace the batch worked on: every namespace it names, or
    /// all of them for an import that takes its namespaces from a column (the same reasoning as
    /// the write-access check such an import is created with). Throws
    /// <see cref="PseudonymizationJobNotFoundException"/> for a batch that never existed, and
    /// <see cref="Authorization.ForbiddenException"/> for one the caller may not see.
    /// </summary>
    Task<BatchDetails> GetDetailsAsync(
        Guid jobId,
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    );
}

/// <summary>
/// One batch as <see cref="IPseudonymizationJobAppService.GetDetailsAsync"/> describes it. The
/// positional members are the summary, safe for anyone who may see the batch at all: who started
/// it and when, what it did, and to which namespaces - never its column layout, failure reason or
/// files. <c>Full</c> is the batch itself, for its creator and admins; null for everyone else.
/// </summary>
public record BatchDetails(
    Guid Id,
    PseudonymizationJobDirection Direction,
    PseudonymizationJobStatus Status,
    string? OriginalFileName,
    IReadOnlyList<string> Namespaces,
    long RowsProcessed,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastUpdatedAt,
    string CreatedByName,
    DateTimeOffset? DeletedAt,
    string? DeletedByName,
    PseudonymizationJob? Full
)
{
    /// <summary>Whether the output can be downloaded from the batch page.</summary>
    public bool CanDownload =>
        Full is not null && DeletedAt is null && Status == PseudonymizationJobStatus.Completed;
}

/// <summary>
/// A presigned S3 request for the caller to send directly - see
/// <see cref="IPseudonymizationJobAppService.CreateJobAsync"/> and
/// <see cref="IPseudonymizationJobAppService.GetDownloadUrlAsync"/>. <paramref name="Headers"/>
/// are part of the signature: a request leaving one out or sending a different value is
/// rejected by S3, so a client must send them exactly as given.
/// </summary>
public record PresignedUrl(
    string Method,
    string Url,
    IReadOnlyDictionary<string, string> Headers,
    DateTimeOffset ExpiresAt
);

/// <summary>A page of <see cref="IPseudonymizationJobAppService.ListPageAsync"/>.</summary>
/// <param name="Jobs">This page's jobs, newest first.</param>
/// <param name="NextPageToken">The token for the next page, or null on the last one.</param>
public record PseudonymizationJobPage(
    IReadOnlyList<PseudonymizationJob> Jobs,
    string? NextPageToken
);

/// <summary>
/// One CSV job to create, other than an export - see <see cref="CreateCsvExportJobRequest"/> for
/// why that one has a request of its own.
///
/// <paramref name="PseudonymizeMode"/> decides what becomes of an original value the namespace
/// holds no pseudonym for (see <see cref="Data.Models.PseudonymizeMode"/>). It is only valid to
/// set away from its default on a <see cref="PseudonymizationJobDirection.Pseudonymize"/> job;
/// every other direction rejects it rather than ignoring it, so a caller asking for a guarantee
/// that job cannot give is told so instead of quietly receiving the default behavior.
///
/// <paramref name="UnresolvedValueReplacement"/> is what a
/// <see cref="Data.Models.PseudonymizeMode.ReplaceIfMissing"/> job writes in place of such a value -
/// empty, a blank cell, by default. Rejected when non-empty on any other mode, for the same reason.
/// </summary>
public record CreateCsvJobRequest(
    CsvFileEncoding Encoding,
    string Delimiter,
    bool HasHeaderRow,
    IReadOnlyList<ColumnMapping> ColumnMappings,
    PseudonymizationJobDirection Direction = PseudonymizationJobDirection.Pseudonymize,
    string? OriginalFileName = null,
    PseudonymizeMode PseudonymizeMode = PseudonymizeMode.CreateIfMissing,
    string UnresolvedValueReplacement = ""
);

/// <summary>
/// An export has no file to describe, so it takes the namespace and the output's formatting
/// directly rather than reusing <see cref="CreateCsvJobRequest"/> and leaving half of it
/// meaningless. <paramref name="OriginalValueColumn"/>/<paramref name="PseudonymValueColumn"/> name
/// the two columns written out, defaulting to what
/// <see cref="PseudonymizationJobDirection.Import"/> expects to read back in.
/// </summary>
public record CreateCsvExportJobRequest(
    string NamespaceName,
    CsvFileEncoding Encoding = CsvFileEncoding.Utf8,
    string Delimiter = ",",
    string OriginalValueColumn = CsvNamespaceColumns.OriginalValue,
    string PseudonymValueColumn = CsvNamespaceColumns.PseudonymValue
);

/// <summary>
/// The column names a namespace import/export file uses by default. Shared by the export request
/// above and the admin UI's import form, so a file exported from one namespace imports into
/// another without the operator having to restate the column names on either side.
/// </summary>
public static class CsvNamespaceColumns
{
    public const string OriginalValue = "original";
    public const string PseudonymValue = "pseudonym";
}

public class PseudonymizationJobNotFoundException(Guid jobId)
    : VfpsException(VfpsErrorKind.NotFound, $"The requested batch '{jobId}' does not exist.")
{
    public Guid JobId { get; } = jobId;
}

/// <summary>
/// Thrown when a batch exists but isn't in a state that allows what was asked of it - downloading
/// one that hasn't completed, deleting one that is still running, starting one whose input never
/// arrived.
/// </summary>
public class PseudonymizationJobStateException(string message)
    : VfpsException(VfpsErrorKind.FailedPrecondition, message);
