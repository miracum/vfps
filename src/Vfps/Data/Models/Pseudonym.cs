namespace Vfps.Data.Models;

public class Pseudonym : TracksCreationAndUpdates
{
    public required string OriginalValue { get; set; }
    public required string PseudonymValue { get; set; }
    public required string NamespaceName { get; set; }

    /// <summary>
    /// Distinguishes multiple pseudonyms stored for the same (NamespaceName, OriginalValue) in a
    /// multi-psn namespace (see <see cref="Namespace.AllowsMultiplePseudonyms"/>), assigned in
    /// creation order starting at 0. Always 0 for a namespace that never allows more than one
    /// pseudonym per original value - part of the primary key so that case is unaffected.
    /// </summary>
    public long SequenceNumber { get; set; }

    /// <summary>
    /// The client-supplied request id of the Append call that stored this pseudonym, if it carried
    /// one (see <see cref="AppServices.IPseudonymAppService.AppendAsync"/> and AIP-155). Unique per
    /// namespace, which is what makes a retried Append return this row instead of storing another.
    /// Null for every pseudonym stored any other way. Written in the same INSERT as the pseudonym
    /// itself, so there is no window in which one exists without the other.
    /// </summary>
    public Guid? AppendRequestId { get; set; }

    /// <summary>
    /// The <c>sub</c> of whoever caused this pseudonym to be stored: the caller of Create, Append
    /// or Import, or - for a batch - the user who started the batch. A service account's subject
    /// is <c>service-account:&lt;name&gt;</c> (see <see cref="Authorization.AccessTokenPrincipal"/>).
    /// Resolved to something readable through <see cref="Principal"/>. Null for every pseudonym
    /// stored before this was recorded, which is not the same as "nobody": it means unknown.
    /// </summary>
    /// <remarks>
    /// Written in the same INSERT as the pseudonym and never updated afterwards: the store never
    /// overwrites a pseudonym, so the first caller to store it stays its creator, however many
    /// later calls return it.
    /// </remarks>
    public string? CreatedBy { get; set; }

    /// <summary>
    /// The batch (<see cref="PseudonymizationJob"/>) that stored this pseudonym, if one did. Not a
    /// foreign key: finished batches can be deleted, and the pseudonyms they stored outlive them.
    /// <see cref="CreatedBy"/> still names the user who started the batch after that.
    /// </summary>
    public Guid? CreatedByBatchId { get; set; }
}
