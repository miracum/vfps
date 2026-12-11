using Vfps.Data.Models;

namespace Vfps.Data;

/// <summary>
/// Store and retrieve pseudonyms.
/// </summary>
public interface IPseudonymRepository
{
    /// <summary>
    /// Stores each of <paramref name="pseudonyms"/> iff one with the same namespace, original
    /// value and sequence number doesn't already exist, in a single round trip. Callers must
    /// dedupe <paramref name="pseudonyms"/> by (NamespaceName, OriginalValue, SequenceNumber)
    /// first - passing the same key twice wastes a row rather than causing incorrect results.
    /// </summary>
    /// <returns>
    /// One entry per distinct (NamespaceName, OriginalValue, SequenceNumber) in
    /// <paramref name="pseudonyms"/> - the newly stored row, or the one already there - except
    /// for a key with nothing stored whose pseudonym value is already taken in its namespace, by
    /// another key or by an earlier row of the same call: that row is skipped and its key left
    /// out, for the caller to regenerate or report. A concurrent writer racing the same key is
    /// covered: the rows missing after the first round trip are run once more.
    /// </returns>
    /// <param name="pseudonyms">The rows to store.</param>
    /// <param name="createdById">
    /// Stored as <see cref="Pseudonym.CreatedById"/> on every row this call inserts - rows already
    /// there keep their own. Null for none.
    /// </param>
    /// <param name="cancellationToken">Cancels the call.</param>
    Task<IReadOnlyList<Pseudonym>> CreateIfNotExistBatchAsync(
        IReadOnlyList<Pseudonym> pseudonyms,
        long? createdById,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Fetches every pseudonym stored for a given (NamespaceName, OriginalValue), ordered by
    /// SequenceNumber ascending. At most one row for a namespace that never allows more than one
    /// pseudonym per original value; possibly several for a multi-psn namespace (see
    /// <see cref="Namespace.AllowsMultiplePseudonyms"/>).
    /// </summary>
    Task<IReadOnlyList<Pseudonym>> FindAllByOriginalValueAsync(
        string namespaceName,
        string originalValue,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// The pseudonym an Append call carrying <paramref name="requestId"/> stored in
    /// <paramref name="namespaceName"/>, or null if no such call succeeded there. Request ids are
    /// scoped to a namespace. See <see cref="Models.Pseudonym.AppendRequestId"/>.
    /// </summary>
    Task<Pseudonym?> FindByAppendRequestIdAsync(
        string namespaceName,
        Guid requestId,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// The first (sequence number 0) pseudonym stored for <paramref name="originalValue"/>, or
    /// null if there is none. Unlike the full set <see cref="FindAllByOriginalValueAsync"/>
    /// returns, this row never changes once stored - a multi-psn namespace only ever adds later
    /// sequence numbers - which is what makes it safe to cache. Takes the whole namespace rather
    /// than its name so a cache can tell it apart from a namespace re-created under the same name.
    /// </summary>
    Task<Pseudonym?> FindFirstByOriginalValueAsync(
        Namespace @namespace,
        string originalValue,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Same as <see cref="FindAllByOriginalValueAsync"/> for many original values at once, in a
    /// single round trip - backs the namespace import path (see
    /// <see cref="AppServices.IPseudonymAppService.ImportTrustedBatchAsync"/>), which has to know
    /// what each row in a chunk would collide with before writing anything. Returns every stored
    /// sequence number for each value, ordered by (OriginalValue, SequenceNumber); values with
    /// nothing stored simply have no entries. Materializing original values is safe here in a way
    /// it wouldn't be for a bulk listing - the caller supplied these exact values itself.
    /// </summary>
    Task<IReadOnlyList<Pseudonym>> FindAllByOriginalValuesAsync(
        string namespaceName,
        IReadOnlyCollection<string> originalValues,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Inserts each of <paramref name="candidates"/> - one per sequence number a Create call
    /// wants to exist for a single original value in <paramref name="namespace"/> (see
    /// <see cref="AppServices.PseudonymAppService.CreateTrustedAsync(Namespace, string, long, AppServices.PseudonymCreator, CancellationToken)"/>)
    /// - iff that sequence number isn't stored yet, and returns every pseudonym stored for the
    /// value, ordered by SequenceNumber - not just the candidates. On Postgres that is a single
    /// round trip: the existence check is the ON CONFLICT itself, so callers don't read what's
    /// stored first. Candidates that lose to an already-stored row are discarded in favor of the
    /// stored one, which is what makes this correct under a concurrent race: callers inserting
    /// overlapping sequence numbers at the same time all end up seeing whatever actually got
    /// persisted. A candidate whose pseudonym value is already stored in the namespace - for this
    /// value under any sequence number, or for any other value - isn't inserted. Takes the
    /// whole namespace rather than its name so a cache can tell it apart from a namespace
    /// re-created under the same name.
    /// </summary>
    /// <returns>
    /// Every stored pseudonym for the value. Covers every candidate's sequence number unless a
    /// candidate's pseudonym value or append request id was already taken in the namespace -
    /// which callers resolve by regenerating the value, or report as a failed upsert.
    /// </returns>
    /// <param name="namespace">The namespace the candidates belong to.</param>
    /// <param name="candidates">One per sequence number to store.</param>
    /// <param name="createdById">As for <see cref="CreateIfNotExistBatchAsync"/>.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    Task<IReadOnlyList<Pseudonym>> CreateSetIfNotExistAsync(
        Namespace @namespace,
        IReadOnlyList<Pseudonym> candidates,
        long? createdById,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Lists pseudonyms in a namespace via keyset/seek pagination, ordered by
    /// (created_at DESC, original_value DESC). Pass the last item of the previous page as
    /// <paramref name="cursor"/> to get the next page, or null to get the first page.
    /// </summary>
    Task<IReadOnlyList<Pseudonym>> ListByNamespaceAsync(
        string namespaceName,
        PseudonymPageCursor? cursor,
        int pageSize,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Counts all pseudonyms in a namespace. This is a full-scan-class operation at scale -
    /// only call it when a caller has explicitly opted into paying for a total count.
    /// </summary>
    Task<long> CountByNamespaceAsync(string namespaceName, CancellationToken cancellationToken);

    /// <summary>
    /// Offset-paged search within a namespace, ordered the same as
    /// <see cref="ListByNamespaceAsync"/> (newest first), so an unfiltered page is served by the
    /// same keyset index instead of a sort over the whole namespace.
    /// <paramref name="searchText"/> is matched against <c>pseudonym_value</c> (and, when
    /// <paramref name="includeOriginalValueInSearch"/> is true, <c>original_value</c>): as a whole
    /// value first, which the indexes on both serve, and only if nothing matches whole as a
    /// substring, case-insensitively. A substring scan can't use a plain b-tree index, so it is a
    /// full scan of the namespace at any scale, and is given up after
    /// <see cref="PseudonymRepository.SubstringSearchTimeout"/> with a
    /// <see cref="TimeoutException"/>. Null or blank returns every row in the namespace,
    /// unfiltered. With <paramref name="includeTotalCount"/>, the total number of matches comes
    /// back with the page - a full-scan-class count for the unfiltered list and a substring
    /// search, so callers paging through one result should ask for it once, not per page; null
    /// otherwise. Callers must only pass <paramref name="includeOriginalValueInSearch"/> true
    /// when the caller already has reverse-lookup access to the namespace - matching against
    /// original values is itself a reverse-lookup-shaped capability (it lets a caller confirm an
    /// original value is present without ever seeing it returned), so this repository trusts the
    /// caller to have already gated it. See
    /// <see cref="AppServices.IPseudonymAppService.SearchAsync"/>.
    /// </summary>
    Task<(IReadOnlyList<Pseudonym> Items, long? TotalCount)> SearchByNamespaceAsync(
        string namespaceName,
        string? searchText,
        bool includeOriginalValueInSearch,
        int skip,
        int take,
        bool includeTotalCount,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Counts all pseudonyms, grouped by namespace. Same full-scan-class cost as
    /// <see cref="CountByNamespaceAsync"/> (across every namespace instead of one) - only called by
    /// the pseudonym-count metric's recompute, never on a request path. Every existing namespace is
    /// present in the result, including those with no pseudonyms at all, which report zero.
    /// </summary>
    Task<IReadOnlyDictionary<string, long>> CountAllGroupedByNamespaceAsync(
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Reverse lookup: finds a pseudonym by its pseudonym_value (revealing original_value).
    /// Backed by the (namespace_name, pseudonym_value) index - see
    /// AddPseudonymKeysetAndReverseLookupIndexes.
    /// </summary>
    Task<Pseudonym?> FindByPseudonymValueAsync(
        string namespaceName,
        string pseudonymValue,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Batched <see cref="FindByPseudonymValueAsync"/>: every stored pseudonym in
    /// <paramref name="namespaceName"/> whose pseudonym_value is one of
    /// <paramref name="pseudonymValues"/>, in one round trip rather than one per value. Backs the
    /// de-pseudonymize CSV direction, whose chunk previously cost one round trip per row.
    ///
    /// Uses the same (namespace_name, pseudonym_value) index as the single-value overload. Unlike
    /// <see cref="FilterExistingPseudonymValuesAsync"/> this materializes the whole row, original
    /// value included - that is the point of a reverse lookup, and the reason this is only
    /// reachable through the reverse-lookup-gated app service methods.
    /// </summary>
    Task<IReadOnlyList<Pseudonym>> FindAllByPseudonymValuesAsync(
        string namespaceName,
        IReadOnlyCollection<string> pseudonymValues,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Returns the subset of <paramref name="pseudonymValues"/> that exist as pseudonym values
    /// in <paramref name="namespaceName"/>. Backs the parent-existence check a child namespace
    /// performs on its original values (see <see cref="Namespace.ParentValidationMode"/>),
    /// batched so a CSV chunk costs one round trip per parent namespace rather than one per row.
    /// Uses the same (namespace_name, pseudonym_value) index as
    /// <see cref="FindByPseudonymValueAsync"/>, and projects just the value - existence is all
    /// the caller needs, and the original values behind these rows must not be materialized.
    /// </summary>
    Task<IReadOnlySet<string>> FilterExistingPseudonymValuesAsync(
        string namespaceName,
        IReadOnlyCollection<string> pseudonymValues,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Takes an exclusive lock on importing into <paramref name="namespaceName"/>, held until the
    /// returned handle is disposed - waiting for it first if another import holds it. The lock
    /// lives in the database, so it excludes imports running on every replica, not just this one.
    ///
    /// Exists for <see cref="AppServices.IPseudonymAppService.ImportTrustedBatchAsync"/>, which
    /// classifies each row against what is already stored and then writes the ones it accepted -
    /// correct only if no other import into the same namespace can write in between. The unique
    /// index on (namespace_name, pseudonym_value) would only turn a clash away at write time,
    /// whereas the lock lets the import report it as a conflict up front, and also keeps two
    /// imports from picking the same next sequence number for one original value. Nothing but
    /// imports takes this lock, so it never delays a pseudonym Create.
    /// </summary>
    /// <remarks>
    /// Holds a pooled connection of its own for as long as it is held, alongside whatever
    /// connection the work done under it uses. A no-op on SQLite, which only ever backs the
    /// single-process test suite.
    /// </remarks>
    Task<IAsyncDisposable> AcquireImportLockAsync(
        string namespaceName,
        CancellationToken cancellationToken
    );
}
