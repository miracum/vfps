namespace Vfps.Data.Models;

/// <summary>
/// One "who stored this" that pseudonyms point at through <see cref="Pseudonym.CreatedById"/>:
/// a user or service account calling directly, or a batch together with the user who started it.
/// </summary>
/// <remarks>
/// A direct caller has one row, shared by everything they store outside a batch; each batch has
/// a row of its own. Batches can be deleted once finished, but this row - and with it who started
/// the batch - stays, which is why the subject is kept here rather than looked up through the batch.
/// Rows are only ever added, never changed.
/// </remarks>
public class Creator
{
    public long Id { get; set; }

    /// <summary>
    /// The <c>sub</c> of the user or service account responsible - for a batch, of whoever started
    /// it. Resolved to a readable name through <see cref="Principal"/>.
    /// </summary>
    public required string Subject { get; set; }

    /// <summary>The batch (<see cref="PseudonymizationJob"/>) that stored the pseudonyms, if one did. Not a foreign key, for the reason above.</summary>
    public Guid? BatchId { get; set; }
}
