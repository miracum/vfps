using System.Data.Common;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Vfps.Data.Models;

namespace Vfps.Data;

/// <inheritdoc/>
public class PseudonymRepository(IDbContextFactory<PseudonymContext> contextFactory)
    : IPseudonymRepository
{
    // The trailing ".seconds" (rather than relying on the exporter's unit-based suffixing) keeps
    // the exported Prometheus name identical to what this repository exposed under
    // prometheus-net: "vfps_upsert_duration_seconds" / "vfps_batch_upsert_duration_seconds".
    //
    // Explicit bucket advice is required: without it the SDK falls back to its default boundaries
    // (0, 5, 10, 25, ... 10000), which are tuned for milliseconds - recorded in seconds, every
    // upsert lands in the first bucket and any quantile computed from it is meaningless. These are
    // the boundaries ASP.NET Core advises for request durations, extended at both ends: a
    // single-row upsert against a nearby database routinely finishes in under 5ms, and a large
    // batch can legitimately run for longer than a request does.
    private static readonly InstrumentAdvice<double> DurationAdvice = new()
    {
        HistogramBucketBoundaries =
        [
            0.001,
            0.0025,
            0.005,
            0.01,
            0.025,
            0.05,
            0.075,
            0.1,
            0.25,
            0.5,
            0.75,
            1,
            2.5,
            5,
            7.5,
            10,
            30,
            60,
        ],
    };

    private static readonly Histogram<double> UpsertDuration = Program.Meter.CreateHistogram(
        "vfps.upsert.duration.seconds",
        unit: "s",
        description: "Histogram of the durations for upserting a pseudonym into the backend database.",
        tags: null,
        advice: DurationAdvice
    );

    private static readonly Histogram<double> BatchUpsertDuration = Program.Meter.CreateHistogram(
        "vfps.batch.upsert.duration.seconds",
        unit: "s",
        description: "Histogram of the durations for upserting a batch of pseudonyms into the backend database in a single round trip.",
        tags: null,
        advice: DurationAdvice
    );

    // The no-op DO UPDATE on the key makes RETURNING hand back the row already stored there. The
    // second, untargeted clause covers every other unique index: a pseudonym value already taken
    // in the namespace, or an append request id already used, skips the row and returns nothing -
    // as the untargeted ON CONFLICT DO NOTHING does on Postgres (see BuildUpsertCte).
    private const string SqliteInsertCommand = """
        INSERT INTO pseudonyms (namespace_name, original_value, pseudonym_value, sequence_number, append_request_id, created_by_id, created_at, last_updated_at)
        VALUES ({0}, {1}, {2}, {3}, {4}, {5}, time('now'), time('now'))
        ON CONFLICT (namespace_name, original_value, sequence_number)
        DO UPDATE SET original_value=excluded.original_value
        WHERE original_value IS excluded.original_value
        ON CONFLICT DO NOTHING
        RETURNING *;
        """;

    // In the text form EF itself stores a Guid in on SQLite - a raw Guid parameter would be
    // written as a blob no query through the model matches.
    private static object SqliteGuid(Guid? value) =>
        (object?)value?.ToString("D").ToUpperInvariant() ?? DBNull.Value;

    /// <summary>
    /// The single-row upsert behind the SQLite path, which only ever backs the single-process
    /// test suite: no concurrent writer can race it there, so one attempt is final. Null when the
    /// row was turned away by another unique index than its key's - its pseudonym value is taken.
    /// </summary>
    private static async Task<Pseudonym?> SqliteUpsertAsync(
        PseudonymContext context,
        Pseudonym pseudonym,
        long? createdById
    )
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            var pseudonyms = await context
                .Pseudonyms.FromSqlRaw(
                    SqliteInsertCommand,
                    pseudonym.NamespaceName,
                    pseudonym.OriginalValue,
                    pseudonym.PseudonymValue,
                    pseudonym.SequenceNumber,
                    SqliteGuid(pseudonym.AppendRequestId),
                    (object?)createdById ?? DBNull.Value
                )
                .AsNoTracking()
                .ToListAsync();
            return pseudonyms.FirstOrDefault();
        }
        finally
        {
            UpsertDuration.Record(stopwatch.Elapsed.TotalSeconds);
        }
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Pseudonym>> CreateIfNotExistBatchAsync(
        IReadOnlyList<Pseudonym> pseudonyms,
        long? createdById,
        CancellationToken cancellationToken
    )
    {
        if (pseudonyms.Count == 0)
        {
            return [];
        }

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        if (!context.Database.IsNpgsql())
        {
            // SQLite is test-only (never production scale - see ListByNamespaceAsync above),
            // so a plain loop over the single-row upsert is simpler than maintaining a second
            // batched SQL dialect purely for test scaffolding.
            var stopwatch = Stopwatch.StartNew();
            try
            {
                return await SequentialFallbackAsync(context, pseudonyms, createdById);
            }
            finally
            {
                BatchUpsertDuration.Record(stopwatch.Elapsed.TotalSeconds);
            }
        }

        var upserted = await RunBatchUpsertAsync(
            context,
            pseudonyms,
            createdById,
            cancellationToken
        );

        // A key can go missing from the result for one of two reasons. A concurrent writer (a
        // different Hangfire job, or another connection entirely) may have committed the same key
        // after this statement took its snapshot: the ON CONFLICT skipped the row, but the
        // statement's own SELECT can't see the winner. Running the missing rows once more takes a
        // fresh snapshot that does - and a key, once committed, stays visible, so once is enough.
        // Or the row's pseudonym value is already taken in the namespace, by another key or by an
        // earlier row of this same batch: re-running skips it again, and it is left for the
        // caller to regenerate.
        if (upserted.Count < pseudonyms.Count)
        {
            var covered = upserted
                .Select(p => (p.NamespaceName, p.OriginalValue, p.SequenceNumber))
                .ToHashSet();
            List<Pseudonym> missing =
            [
                .. pseudonyms.Where(p =>
                    !covered.Contains((p.NamespaceName, p.OriginalValue, p.SequenceNumber))
                ),
            ];
            upserted.AddRange(
                await RunBatchUpsertAsync(context, missing, createdById, cancellationToken)
            );
        }

        return upserted;
    }

    private static async Task<List<Pseudonym>> RunBatchUpsertAsync(
        PseudonymContext context,
        IReadOnlyList<Pseudonym> pseudonyms,
        long? createdById,
        CancellationToken cancellationToken
    )
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            var sql = BuildBatchUpsertSql(pseudonyms, createdById, out var parameters);
            return await context
                .Pseudonyms.FromSqlRaw(sql, parameters)
                .AsNoTracking()
                .ToListAsync(cancellationToken);
        }
        finally
        {
            BatchUpsertDuration.Record(stopwatch.Elapsed.TotalSeconds);
        }
    }

    private async Task<List<Pseudonym>> SequentialFallbackAsync(
        PseudonymContext context,
        IReadOnlyList<Pseudonym> pseudonyms,
        long? createdById
    )
    {
        var results = new List<Pseudonym>(pseudonyms.Count);
        foreach (var pseudonym in pseudonyms)
        {
            var single = await SqliteUpsertAsync(context, pseudonym, createdById);
            if (single is not null)
            {
                results.Add(single);
            }
        }

        return results;
    }

    /// <summary>
    /// Builds one combined "insert whatever's missing, then return every requested row" query
    /// for the whole batch. A single multi-row INSERT ... ON CONFLICT DO NOTHING tolerates the same
    /// key appearing more than once in <paramref name="pseudonyms"/> (Postgres resolves the
    /// conflict against rows already inserted earlier in the same statement), and the closing
    /// UNION (not UNION ALL) dedupes the resulting rows - so this is correct even without the
    /// caller enforcing the "already deduped" precondition, it just costs an extra row on the wire.
    /// </summary>
    // Internal, not private: this is the one piece of CreateIfNotExistBatchAsync unit tests can
    // never otherwise exercise, since ServiceTestBase always runs against SQLite (see
    // CreateIfNotExistBatchAsync's own comment on why) - only ever hit for real against Postgres
    // in production. Exposed (via InternalsVisibleTo) so PseudonymRepositoryTests can verify the
    // generated SQL/parameter shape directly, as a pure function, without needing a real Postgres
    // connection.
    internal static string BuildBatchUpsertSql(
        IReadOnlyList<Pseudonym> pseudonyms,
        long? createdById,
        out object[] parameters
    )
    {
        // The join on sequence_number too (not just namespace_name/original_value) matters for a
        // multi-psn namespace (Namespace.AllowsMultiplePseudonyms): several rows can share
        // (namespace_name, original_value) there, and without it this would return every one of
        // them for a single input row instead of exactly the one sequence number that row asked
        // for.
        return $"""
            {BuildUpsertCte(pseudonyms, createdById, out parameters)}
            SELECT *
            FROM inserted
            UNION
            SELECT p.*
            FROM pseudonyms p
            JOIN input i ON p.namespace_name = i.namespace_name
                AND p.original_value = i.original_value
                AND p.sequence_number = i.sequence_number
            """;
    }

    /// <summary>
    /// The part <see cref="BuildBatchUpsertSql"/> and <see cref="BuildSetUpsertSql"/> share: an
    /// <c>input</c> CTE with one row per pseudonym, and an <c>inserted</c> CTE that stores
    /// whichever of them aren't already there - narrowed further by <paramref name="inputFilter"/>,
    /// a WHERE clause over the <c>input</c> rows, if given. Callers append the final SELECT.
    /// </summary>
    /// <remarks>
    /// The ON CONFLICT names no target, so it covers every unique index rather than just the
    /// primary key: a row whose key is stored already, whose pseudonym value is already taken in
    /// the namespace (by another original value, or by an earlier row of the same statement), or
    /// whose append request id was already used is skipped rather than aborting the whole
    /// statement. Only the first of those has a row for the final SELECT to return; the others
    /// are simply missing from the result, for the caller to tell apart.
    /// </remarks>
    private static string BuildUpsertCte(
        IReadOnlyList<Pseudonym> pseudonyms,
        long? createdById,
        out object[] parameters,
        string inputFilter = ""
    )
    {
        // Only an Append that carries a request id stores one - and then it is the only candidate.
        // Every other caller gets exactly the statement it always did, rather than a fifth column
        // of NULLs (which would also need an explicit type: an untyped NULL parameter in VALUES
        // doesn't infer to uuid).
        var withRequestIds = pseudonyms.Any(p => p.AppendRequestId is not null);
        var columnsPerRow = withRequestIds ? 5 : 4;

        // Who stored the rows travels as one parameter after them rather than as another column
        // per row, which would cut how many rows fit under Postgres' 65,535-parameter limit. Cast
        // explicitly, since a NULL parameter otherwise can't be typed.
        var createdByIdIndex = pseudonyms.Count * columnsPerRow;

        var values = new StringBuilder();
        parameters = new object[pseudonyms.Count * columnsPerRow + 1];
        parameters[createdByIdIndex] = (object?)createdById ?? DBNull.Value;
        for (var i = 0; i < pseudonyms.Count; i++)
        {
            if (i > 0)
            {
                values.Append(", ");
            }

            var baseIndex = i * columnsPerRow;
            values
                .Append('(')
                .Append('{')
                .Append(baseIndex)
                .Append("}, {")
                .Append(baseIndex + 1)
                .Append("}, {")
                .Append(baseIndex + 2)
                .Append("}, {")
                .Append(baseIndex + 3)
                .Append('}');

            parameters[baseIndex] = pseudonyms[i].NamespaceName;
            parameters[baseIndex + 1] = pseudonyms[i].OriginalValue;
            parameters[baseIndex + 2] = pseudonyms[i].PseudonymValue;
            parameters[baseIndex + 3] = pseudonyms[i].SequenceNumber;

            if (withRequestIds)
            {
                values.Append(", {").Append(baseIndex + 4).Append('}');
                parameters[baseIndex + 4] =
                    pseudonyms[i].AppendRequestId
                    ?? throw new ArgumentException(
                        "Either every candidate carries an append request id or none does.",
                        nameof(pseudonyms)
                    );
            }

            values.Append(')');
        }

        var requestIdColumn = withRequestIds ? ", append_request_id" : "";
        var createdByIdParameter = "{" + createdByIdIndex + "}";

        return $"""
            WITH
                input (namespace_name, original_value, pseudonym_value, sequence_number{requestIdColumn}) AS (
                    VALUES {values}
                ),
                inserted AS (
                    INSERT INTO
                        pseudonyms (namespace_name, original_value, pseudonym_value, sequence_number{requestIdColumn}, created_by_id, created_at, last_updated_at)
                    SELECT namespace_name, original_value, pseudonym_value, sequence_number{requestIdColumn}, {createdByIdParameter}::bigint, NOW(), NOW()
                    FROM input
                    {inputFilter}
                    ON CONFLICT DO NOTHING
                    RETURNING *
                )
            """;
    }

    /// <inheritdoc/>
    public async Task<Pseudonym?> FindByAppendRequestIdAsync(
        string namespaceName,
        Guid requestId,
        CancellationToken cancellationToken
    )
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context
            .Pseudonyms.AsNoTracking()
            .FirstOrDefaultAsync(
                p => p.NamespaceName == namespaceName && p.AppendRequestId == requestId,
                cancellationToken
            );
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Pseudonym>> ListByNamespaceAsync(
        string namespaceName,
        PseudonymPageCursor? cursor,
        int pageSize,
        CancellationToken cancellationToken
    )
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        if (context.Database.IsNpgsql())
        {
            // Raw SQL, matching the existing precedent in UpsertAsync above: a row-value
            // comparison maps directly onto the (namespace_name, created_at, original_value)
            // index as a range scan, which a LINQ-translated equivalent isn't guaranteed to do.
            if (cursor is null)
            {
                return await context
                    .Pseudonyms.FromSql(
                        $"""
                        SELECT * FROM pseudonyms
                        WHERE namespace_name = {namespaceName}
                        ORDER BY created_at DESC, original_value DESC, sequence_number DESC
                        LIMIT {pageSize}
                        """
                    )
                    .AsNoTracking()
                    .ToListAsync(cancellationToken);
            }

            return await context
                .Pseudonyms.FromSql(
                    $"""
                    SELECT * FROM pseudonyms
                    WHERE namespace_name = {namespaceName}
                      AND (created_at, original_value, sequence_number)
                        < ({cursor.CreatedAt}, {cursor.OriginalValue}, {cursor.SequenceNumber})
                    ORDER BY created_at DESC, original_value DESC, sequence_number DESC
                    LIMIT {pageSize}
                    """
                )
                .AsNoTracking()
                .ToListAsync(cancellationToken);
        }

        // SQLite (unit tests only, never production scale): page in memory to sidestep any
        // uncertainty about how this provider translates a composite keyset comparison.
        var all = await context
            .Pseudonyms.AsNoTracking()
            .Where(p => p.NamespaceName == namespaceName)
            .ToListAsync(cancellationToken);

        IEnumerable<Pseudonym> ordered = all.OrderByDescending(p => p.CreatedAt)
            .ThenByDescending(p => p.OriginalValue, StringComparer.Ordinal)
            .ThenByDescending(p => p.SequenceNumber);

        if (cursor is not null)
        {
            ordered = ordered.SkipWhile(p =>
                !(
                    p.CreatedAt < cursor.CreatedAt
                    || (
                        p.CreatedAt == cursor.CreatedAt
                        && string.CompareOrdinal(p.OriginalValue, cursor.OriginalValue) < 0
                    )
                    || (
                        p.CreatedAt == cursor.CreatedAt
                        && p.OriginalValue == cursor.OriginalValue
                        && p.SequenceNumber < cursor.SequenceNumber
                    )
                )
            );
        }

        return [.. ordered.Take(pageSize)];
    }

    /// <inheritdoc/>
    public async Task<long> CountByNamespaceAsync(
        string namespaceName,
        CancellationToken cancellationToken
    )
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context
            .Pseudonyms.AsNoTracking()
            .Where(p => p.NamespaceName == namespaceName)
            .LongCountAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<string, long>> CountAllGroupedByNamespaceAsync(
        CancellationToken cancellationToken
    )
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var counted = await context
            .Pseudonyms.AsNoTracking()
            .GroupBy(p => p.NamespaceName)
            .Select(g => new { Namespace = g.Key, Count = g.LongCount() })
            .ToDictionaryAsync(x => x.Namespace, x => x.Count, cancellationToken);

        // A GROUP BY over pseudonyms can't produce a row for a namespace that has none, so the
        // namespaces are listed separately and the gaps filled with zero. Deliberately a second
        // query rather than the obvious LEFT JOIN from namespaces: the join forces every row
        // through a hash join before aggregating, which costs the parallel partial aggregate that
        // makes the count above bearable at all (measured on 5M rows: 346ms for these two queries
        // against 1493ms for the join). This one reads a table with a row per namespace.
        var allNamespaces = await context
            .Namespaces.AsNoTracking()
            .Select(n => n.Name)
            .ToListAsync(cancellationToken);

        return allNamespaces.ToDictionary(
            name => name,
            name => counted.GetValueOrDefault(name, 0L)
        );
    }

    /// <summary>
    /// How long a substring search by <see cref="SearchByNamespaceAsync"/> may take before it's
    /// given up with a <see cref="TimeoutException"/>. No index serves a match anywhere inside a
    /// value, so counting the matches reads the whole namespace - 15s for 100 million pseudonyms
    /// on an idle server - and finding a page of rare ones can read all of it again in index
    /// order, which took minutes. Without a deadline of its own the search ran into the
    /// connection's command timeout instead, and the retrying execution strategy started it
    /// over, again and again, while the page kept spinning.
    /// </summary>
    internal static readonly TimeSpan SubstringSearchTimeout = TimeSpan.FromMinutes(2);

    /// <inheritdoc/>
    public async Task<(IReadOnlyList<Pseudonym> Items, long? TotalCount)> SearchByNamespaceAsync(
        string namespaceName,
        string? searchText,
        bool includeOriginalValueInSearch,
        int skip,
        int take,
        bool includeTotalCount,
        CancellationToken cancellationToken
    )
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var inNamespace = context
            .Pseudonyms.AsNoTracking()
            .Where(p => p.NamespaceName == namespaceName);

        var trimmedSearch = string.IsNullOrWhiteSpace(searchText) ? null : searchText.Trim();
        if (trimmedSearch is null)
        {
            return await PageAsync(inNamespace, skip, take, includeTotalCount, cancellationToken);
        }

        // A whole value first: what is searched for is usually a pseudonym or an original value
        // copied from somewhere else, and those are lookups in the unique index on the pseudonym
        // values and in the primary key - milliseconds, against a substring search that reads the
        // whole namespace. Only when nothing matches whole does the search fall back to parts of
        // values. The original value is only compared under the same condition as below.
        var wholeMatches = includeOriginalValueInSearch
            ? inNamespace.Where(p =>
                p.PseudonymValue == trimmedSearch || p.OriginalValue == trimmedSearch
            )
            : inNamespace.Where(p => p.PseudonymValue == trimmedSearch);
        if (await wholeMatches.AnyAsync(cancellationToken))
        {
            return await PageAsync(wholeMatches, skip, take, includeTotalCount, cancellationToken);
        }

        IQueryable<Pseudonym> substringMatches;
        if (context.Database.IsNpgsql())
        {
            var pattern = $"%{EscapeLikePattern(trimmedSearch)}%";
            substringMatches = includeOriginalValueInSearch
                ? inNamespace.Where(p =>
                    EF.Functions.ILike(p.PseudonymValue, pattern, LikeEscapeCharacter)
                    || EF.Functions.ILike(p.OriginalValue, pattern, LikeEscapeCharacter)
                )
                : inNamespace.Where(p =>
                    EF.Functions.ILike(p.PseudonymValue, pattern, LikeEscapeCharacter)
                );
        }
        else
        {
            // SQLite (test-only, never production scale - same reasoning as
            // ListByNamespaceAsync above): EF.Functions.ILike is Npgsql-only, so fall back to
            // a plain case-insensitive Contains, which EF translates to SQLite's LOWER().
            var needle = trimmedSearch.ToLowerInvariant();
            substringMatches = includeOriginalValueInSearch
                ? inNamespace.Where(p =>
                    p.PseudonymValue.ToLower().Contains(needle)
                    || p.OriginalValue.ToLower().Contains(needle)
                )
                : inNamespace.Where(p => p.PseudonymValue.ToLower().Contains(needle));
        }

        // A deadline on the token rather than the command timeout: the retrying execution
        // strategy (EnableRetryOnFailure in Program.cs) starts a timed-out command over, but never
        // a canceled one. The command timeout is turned off (0) so that it can't end the search
        // first.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(SubstringSearchTimeout);
        context.Database.SetCommandTimeout(0);
        try
        {
            return await PageAsync(substringMatches, skip, take, includeTotalCount, deadline.Token);
        }
        catch (OperationCanceledException)
            when (deadline.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException(
                $"Searching for part of a value took longer than {SubstringSearchTimeout.TotalMinutes:0.#} minutes."
            );
        }
    }

    private static async Task<(IReadOnlyList<Pseudonym> Items, long? TotalCount)> PageAsync(
        IQueryable<Pseudonym> query,
        int skip,
        int take,
        bool includeTotalCount,
        CancellationToken cancellationToken
    )
    {
        long? totalCount = includeTotalCount ? await query.LongCountAsync(cancellationToken) : null;

        // Newest first, in exactly the reverse of the keyset index's column order
        // (ix_pseudonyms_namespace_name_created_at_original_value_sequence_number), so an
        // unfiltered page is a backward scan of that index that stops after skip + take rows.
        // Any other tie-breaker (pseudonym_value, say) makes Postgres read and sort the whole
        // namespace to find the first page.
        var items = await query
            .OrderByDescending(p => p.CreatedAt)
            .ThenByDescending(p => p.OriginalValue)
            .ThenByDescending(p => p.SequenceNumber)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    private const string LikeEscapeCharacter = "\\";

    private static string EscapeLikePattern(string value) =>
        value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    /// <inheritdoc/>
    public async Task<Pseudonym?> FindByPseudonymValueAsync(
        string namespaceName,
        string pseudonymValue,
        CancellationToken cancellationToken
    )
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context
            .Pseudonyms.AsNoTracking()
            .Where(p => p.NamespaceName == namespaceName && p.PseudonymValue == pseudonymValue)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Pseudonym>> FindAllByPseudonymValuesAsync(
        string namespaceName,
        IReadOnlyCollection<string> pseudonymValues,
        CancellationToken cancellationToken
    )
    {
        if (pseudonymValues.Count == 0)
        {
            return [];
        }

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        // Contains() over a collection is translated by the Npgsql provider to `= ANY(@p)` - one
        // array parameter, so the SQL text is identical whatever the chunk size and stays
        // plan-cacheable, rather than an IN list whose parameter count changes per call.
        return await context
            .Pseudonyms.AsNoTracking()
            .Where(p =>
                p.NamespaceName == namespaceName && pseudonymValues.Contains(p.PseudonymValue)
            )
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlySet<string>> FilterExistingPseudonymValuesAsync(
        string namespaceName,
        IReadOnlyCollection<string> pseudonymValues,
        CancellationToken cancellationToken
    )
    {
        if (pseudonymValues.Count == 0)
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var found = await context
            .Pseudonyms.AsNoTracking()
            .Where(p =>
                p.NamespaceName == namespaceName && pseudonymValues.Contains(p.PseudonymValue)
            )
            .Select(p => p.PseudonymValue)
            .Distinct()
            .ToListAsync(cancellationToken);

        return new HashSet<string>(found, StringComparer.Ordinal);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Pseudonym>> FindAllByOriginalValueAsync(
        string namespaceName,
        string originalValue,
        CancellationToken cancellationToken
    )
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context
            .Pseudonyms.AsNoTracking()
            .Where(p => p.NamespaceName == namespaceName && p.OriginalValue == originalValue)
            .OrderBy(p => p.SequenceNumber)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<Pseudonym?> FindFirstByOriginalValueAsync(
        Namespace @namespace,
        string originalValue,
        CancellationToken cancellationToken
    )
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context
            .Pseudonyms.AsNoTracking()
            .FirstOrDefaultAsync(
                p =>
                    p.NamespaceName == @namespace.Name
                    && p.OriginalValue == originalValue
                    && p.SequenceNumber == 0,
                cancellationToken
            );
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Pseudonym>> FindAllByOriginalValuesAsync(
        string namespaceName,
        IReadOnlyCollection<string> originalValues,
        CancellationToken cancellationToken
    )
    {
        if (originalValues.Count == 0)
        {
            return [];
        }

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context
            .Pseudonyms.AsNoTracking()
            .Where(p =>
                p.NamespaceName == namespaceName && originalValues.Contains(p.OriginalValue)
            )
            .OrderBy(p => p.OriginalValue)
            .ThenBy(p => p.SequenceNumber)
            .ToListAsync(cancellationToken);
    }

    // The same rare race CreateIfNotExistBatchAsync re-runs its missing rows once for: a second
    // statement sees whatever a concurrent writer committed under the same key.
    private const int MaxSetUpsertAttempts = 2;

    // INSERT ... ON CONFLICT DO SELECT is new in PostgreSQL 19.
    private const int OnConflictDoSelectMinimumMajorVersion = 19;

    // The server's major version, read once by the first call that needs it; 0 until then. An
    // upgrade under a running app at worst leaves it on the older statement, which every version
    // runs. A downgrade - only possible by restoring into a new, older cluster - is caught where
    // ON CONFLICT DO SELECT fails to parse, which resets this.
    private int serverMajorVersion;

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Pseudonym>> CreateSetIfNotExistAsync(
        Namespace @namespace,
        IReadOnlyList<Pseudonym> candidates,
        long? createdById,
        CancellationToken cancellationToken
    )
    {
        if (candidates.Count == 0)
        {
            return [];
        }

        var first = candidates[0];

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        if (!context.Database.IsNpgsql())
        {
            // SQLite is test-only (see CreateIfNotExistBatchAsync above), so the extra round trips
            // of separate reads around the insert cost nothing that matters there. The read
            // before it stands in for BuildSetUpsertSql's NOT EXISTS.
            var storedValues = (
                await FindAllByOriginalValueAsync(
                    first.NamespaceName,
                    first.OriginalValue,
                    cancellationToken
                )
            )
                .Select(p => p.PseudonymValue)
                .ToHashSet(StringComparer.Ordinal);
            await CreateIfNotExistBatchAsync(
                [.. candidates.Where(c => !storedValues.Contains(c.PseudonymValue))],
                createdById,
                cancellationToken
            );
            return await FindAllByOriginalValueAsync(
                first.NamespaceName,
                first.OriginalValue,
                cancellationToken
            );
        }

        if (
            !@namespace.AllowsMultiplePseudonyms
            && candidates is [{ SequenceNumber: 0, AppendRequestId: null } candidate]
            && await SupportsOnConflictDoSelectAsync(context, cancellationToken)
        )
        {
            var storedSingle = await TryCreateSingleIfNotExistAsync(
                context,
                candidate,
                createdById,
                cancellationToken
            );
            if (storedSingle is not null)
            {
                return storedSingle;
            }
        }

        var sql = BuildSetUpsertSql(candidates, createdById, out var parameters);

        List<Pseudonym> stored = [];
        for (var attempt = 0; attempt < MaxSetUpsertAttempts; attempt++)
        {
            var stopwatch = Stopwatch.StartNew();
            try
            {
                stored = await context
                    .Pseudonyms.FromSqlRaw(sql, parameters)
                    .AsNoTracking()
                    .ToListAsync(cancellationToken);
            }
            finally
            {
                BatchUpsertDuration.Record(stopwatch.Elapsed.TotalSeconds);
            }

            // A candidate goes missing for one of three reasons. A concurrent writer may have
            // committed the same key after this statement took its snapshot: the ON CONFLICT then
            // skips the candidate, but the snapshot can't see the winning row either. Re-running
            // the statement takes a fresh snapshot that does. Or its pseudonym value is already
            // stored for this original value, so the NOT EXISTS skipped it - that row is in
            // `stored`, and re-running would only skip it again. Or its pseudonym value or append
            // request id is already taken by another original value, which the ON CONFLICT
            // skipped and a re-run would too. Either way the caller gets the set as it is and
            // decides from the missing sequence number - regenerating, or failing the call.
            var storedSequenceNumbers = stored.Select(p => p.SequenceNumber).ToHashSet();
            var storedValues = stored
                .Select(p => p.PseudonymValue)
                .ToHashSet(StringComparer.Ordinal);
            if (
                !candidates.Any(c =>
                    !storedSequenceNumbers.Contains(c.SequenceNumber)
                    && !storedValues.Contains(c.PseudonymValue)
                )
            )
            {
                break;
            }
        }

        return stored;
    }

    /// <summary>
    /// The single-pseudonym case of <see cref="CreateSetIfNotExistAsync"/> as one
    /// <c>INSERT ... ON CONFLICT DO SELECT</c>: it returns the row just inserted or the one
    /// already stored under the candidate's key - including one a concurrent writer committed
    /// after this statement started, which the CTE behind <see cref="BuildSetUpsertSql"/> can't
    /// see and has to retry for. Only for a namespace that allows a single pseudonym per original
    /// value: there the stored set is at most the one sequence-0 row, so the conflicting row is
    /// the whole set, and the CTE's NOT EXISTS (no other sequence number may already hold the
    /// candidate's value) has nothing to check.
    /// </summary>
    /// <returns>
    /// The stored row; an empty list if the candidate's pseudonym value is already taken in the
    /// namespace, so nothing was stored; or <see langword="null"/> if the server turned out not to
    /// support <c>DO SELECT</c> after all, for the caller to fall back to the CTE.
    /// </returns>
    private async Task<IReadOnlyList<Pseudonym>?> TryCreateSingleIfNotExistAsync(
        PseudonymContext context,
        Pseudonym candidate,
        long? createdById,
        CancellationToken cancellationToken
    )
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            var stored = await context
                .Pseudonyms.FromSqlRaw(
                    """
                    INSERT INTO
                        pseudonyms (namespace_name, original_value, pseudonym_value, sequence_number, created_by_id, created_at, last_updated_at)
                    VALUES ({0}, {1}, {2}, {3}, {4}::bigint, NOW(), NOW())
                    ON CONFLICT (namespace_name, original_value, sequence_number) DO SELECT
                    RETURNING *
                    """,
                    candidate.NamespaceName,
                    candidate.OriginalValue,
                    candidate.PseudonymValue,
                    candidate.SequenceNumber,
                    (object?)createdById ?? DBNull.Value
                )
                .AsNoTracking()
                .ToListAsync(cancellationToken);

            return [stored.Single()];
        }
        // Matched on the PostgresException wherever it is: the exception processor the app
        // registers (UseExceptionProcessor) wraps a unique violation in a UniqueConstraintException
        // even for a raw query like this one.
        catch (Exception ex)
            when ((ex as PostgresException ?? ex.InnerException as PostgresException)
                    is {
                        SqlState: PostgresErrorCodes.UniqueViolation,
                        ConstraintName: PseudonymContext.PseudonymValueIndexName,
                    }
            )
        {
            // DO SELECT can only name the one arbiter it selects from, so a candidate whose
            // pseudonym value another original value already holds aborts the statement here
            // instead of being skipped. Nothing was stored, which an empty set tells the app
            // service: it regenerates the value and tries again. Falling back to the CTE would
            // gain nothing - had a concurrent writer stored a row under the candidate's key in the
            // meantime, the next attempt's DO SELECT returns that row anyway.
            return [];
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.SyntaxError)
        {
            // Only reachable if the cluster was swapped for an older major version under a
            // running app: re-read the version on the next call instead of failing every Create.
            Volatile.Write(ref serverMajorVersion, 0);
            return null;
        }
        finally
        {
            BatchUpsertDuration.Record(stopwatch.Elapsed.TotalSeconds);
        }
    }

    private async Task<bool> SupportsOnConflictDoSelectAsync(
        PseudonymContext context,
        CancellationToken cancellationToken
    )
    {
        var major = Volatile.Read(ref serverMajorVersion);
        if (major == 0)
        {
            // Npgsql learns the version from the server's startup message, so reading it costs
            // no round trip of its own - only an open connection, which the query that follows
            // takes from the pool again. Under the same retry strategy as every other call here.
            major = await context
                .Database.CreateExecutionStrategy()
                .ExecuteAsync(
                    context,
                    static async (ctx, ct) =>
                    {
                        await ctx.Database.OpenConnectionAsync(ct);
                        try
                        {
                            return ((NpgsqlConnection)ctx.Database.GetDbConnection())
                                .PostgreSqlVersion
                                .Major;
                        }
                        finally
                        {
                            await ctx.Database.CloseConnectionAsync();
                        }
                    },
                    cancellationToken
                );
            Volatile.Write(ref serverMajorVersion, major);
        }

        return major >= OnConflictDoSelectMinimumMajorVersion;
    }

    /// <summary>
    /// Builds the single round trip behind <see cref="CreateSetIfNotExistAsync"/>: insert
    /// whichever of the candidates' sequence numbers aren't stored yet, and return every row
    /// stored for their (namespace_name, original_value) - both the ones just inserted and the
    /// ones that were already there. The two halves of the UNION can't overlap: a data-modifying
    /// CTE's rows aren't visible to the rest of the statement's snapshot.
    /// </summary>
    /// <remarks>
    /// A candidate whose pseudonym value is already stored in the namespace - for this original
    /// value under any sequence number, or for any other original value - isn't inserted; its
    /// sequence number is simply missing from the result. The NOT EXISTS catches the first case
    /// up front, and the unique index on (namespace_name, pseudonym_value) behind the untargeted
    /// ON CONFLICT catches both, including against a concurrent writer neither snapshot can see.
    /// </remarks>
    // Internal for the same reason as BuildBatchUpsertSql: Postgres-only, so unit tests can only
    // verify it as a pure function.
    internal static string BuildSetUpsertSql(
        IReadOnlyList<Pseudonym> candidates,
        long? createdById,
        out object[] parameters
    )
    {
        // Every candidate shares (namespace_name, original_value), so the first candidate's
        // placeholders ({0} and {1}) stand for all of them, in the NOT EXISTS as well as in the
        // final SELECT.
        const string skipValuesAlreadyStored = """
            WHERE NOT EXISTS (
                SELECT 1
                FROM pseudonyms p
                WHERE p.namespace_name = {0}
                    AND p.original_value = {1}
                    AND p.pseudonym_value = input.pseudonym_value
            )
            """;

        return $$"""
            {{BuildUpsertCte(candidates, createdById, out parameters, skipValuesAlreadyStored)}}
            SELECT *
            FROM inserted
            UNION
            SELECT *
            FROM pseudonyms
            WHERE namespace_name = {0} AND original_value = {1}
            ORDER BY sequence_number
            """;
    }

    // The first key of every advisory lock this app takes - "vfps" in ASCII. Locks taken with two
    // int keys never overlap ones taken with a single bigint key, so this keeps them clear of any
    // other user of the database's advisory lock space, and leaves room for other lock kinds here.
    private const int ImportLockClassId = 0x76667073;

    /// <inheritdoc/>
    public async Task<IAsyncDisposable> AcquireImportLockAsync(
        string namespaceName,
        CancellationToken cancellationToken
    )
    {
        var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        if (!context.Database.IsNpgsql())
        {
            await context.DisposeAsync();
            return NoImportLock.Instance;
        }

        // Transaction-scoped rather than a session-level pg_advisory_lock: the lock then ends with
        // the transaction however that ends - rolled back on dispose, or by the server when the
        // connection drops - so it can't outlive this handle on a connection returned to the pool.
        // Opened on the context's connection through ADO.NET rather than EF's BeginTransaction,
        // which a retrying execution strategy refuses outside of its own ExecuteAsync - and the
        // transaction has to stay open after that returns.
        DbTransaction? transaction = null;
        try
        {
            // Under the same retry strategy every other database call here gets (see
            // EnableRetryOnFailure in Program.cs), so an import rides out a connection blip while
            // taking the lock just as it does everywhere else.
            await context
                .Database.CreateExecutionStrategy()
                .ExecuteAsync(
                    async ct =>
                    {
                        // A retry starts over on a fresh connection: whatever the failed attempt
                        // left open is broken by definition.
                        if (transaction is not null)
                        {
                            await transaction.DisposeAsync();
                            transaction = null;
                        }

                        await context.Database.CloseConnectionAsync();
                        await context.Database.OpenConnectionAsync(ct);

                        var connection = context.Database.GetDbConnection();
                        transaction = await connection.BeginTransactionAsync(ct);

                        await using var command = connection.CreateCommand();
                        command.Transaction = transaction;
                        // hashtext rather than a hash computed here: every replica asks the same
                        // server, so its answer is consistent by construction. Two namespaces
                        // that happen to share a hash merely take turns importing.
                        command.CommandText =
                            "SELECT pg_advisory_xact_lock(@classId, hashtext(@namespaceName))";
                        AddParameter(command, "classId", ImportLockClassId);
                        AddParameter(command, "namespaceName", namespaceName);
                        await command.ExecuteNonQueryAsync(ct);
                    },
                    cancellationToken
                );
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }

            await context.DisposeAsync();
            throw;
        }

        return new ImportLock(context, transaction!);
    }

    private static void AddParameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private sealed class ImportLock(PseudonymContext context, DbTransaction transaction)
        : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try
            {
                // Rolling back is what releases a transaction-scoped advisory lock. Nothing was
                // written through this transaction, so there is nothing to commit - and on a
                // connection that has already dropped, the server released the lock with it.
                await transaction.DisposeAsync();
            }
            finally
            {
                await context.DisposeAsync();
            }
        }
    }

    private sealed class NoImportLock : IAsyncDisposable
    {
        public static readonly NoImportLock Instance = new();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
