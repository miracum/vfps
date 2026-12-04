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
    /// Who stored this pseudonym: the <see cref="Creator"/> row naming the user or service account
    /// responsible, and the batch that did the storing if it was one. Null for every pseudonym
    /// stored before this was recorded, which is not the same as "nobody": it means unknown.
    /// </summary>
    /// <remarks>
    /// An id into a small table rather than the subject and batch id themselves: this is by far the
    /// largest table, and 8 bytes per row instead of a text subject plus a uuid is what keeps the
    /// record of who stored each pseudonym cheap. Written in the same INSERT as the pseudonym and
    /// never updated afterwards: the store never overwrites a pseudonym, so the first caller to
    /// store it stays its creator, however many later calls return it. No foreign key, the same as
    /// the rest of this table's audit columns: it would only add a lookup to every insert.
    /// </remarks>
    public long? CreatedById { get; set; }
}
