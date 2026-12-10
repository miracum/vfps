using System.Diagnostics;
using Microsoft.EntityFrameworkCore;

namespace Vfps.Data;

/// <summary>
/// Run before the migration that makes (namespace_name, pseudonym_value) unique
/// (<see cref="MigrationId"/>): finds the pseudonym values that are already stored for more than
/// one original value, which the unique index can't be built over.
/// </summary>
/// <remarks>
/// <para>
/// Before that migration nothing stopped two original values from being given the same random
/// pseudonym - at 50 million pseudonyms of 9 Base32 characters it happens a few dozen times. Such
/// a pseudonym can't be fixed automatically: both original values' pseudonym may already be in
/// use downstream, so which one keeps it, and what happens to the other, is the data owner's call.
/// Left to the migration, the failure would be an opaque <c>23505</c> from
/// <c>CREATE UNIQUE INDEX CONCURRENTLY</c>, with an INVALID index left behind; this says which
/// namespaces are affected and how to find the rows, before anything is changed.
/// </para>
/// <para>
/// Only a courtesy, not a guarantee: instances still running the previous version can store new
/// duplicates between this check and the index build, which then fails as it would have anyway.
/// </para>
/// <para>
/// Logs counts only, never a pseudonym or an original value: migration logs are read by more
/// people, and kept longer, than the database itself.
/// </para>
/// </remarks>
internal static class PseudonymValueDuplicateCheck
{
    /// <summary>The migration that adds the unique index this check clears the way for.</summary>
    public const string MigrationId = "20261210125324_MakePseudonymValueIndexUnique";

    /// <summary>
    /// A full pass over the (namespace_name, pseudonym_value) index - seconds for tens of millions
    /// of rows, but well past the default 30s command timeout for a few hundred million on slow
    /// storage. The migration that follows reads the same rows to build the unique index anyway.
    /// </summary>
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Every namespace holding at least one pseudonym value stored for more than one original
    /// value, with how many such values it holds and how many rows carry them. Columns in snake
    /// case: the context's naming convention maps <see cref="NamespaceDuplicates"/> onto them.
    /// </summary>
    private const string SummaryQuery = """
        SELECT namespace_name,
               count(*) AS duplicated_value_count,
               sum(row_count)::bigint AS affected_row_count
        FROM (
            SELECT namespace_name, count(*) AS row_count
            FROM pseudonyms
            GROUP BY namespace_name, pseudonym_value
            HAVING count(*) > 1
        ) duplicates
        GROUP BY namespace_name
        ORDER BY namespace_name
        """;

    /// <summary>
    /// Printed for the operator to run themselves: unlike the log, it shows the values - which is
    /// what resolving them takes. Oldest row first per pseudonym, as that is most likely the one
    /// it was first handed out for.
    /// </summary>
    private const string ListingQuery = """
        SELECT namespace_name, pseudonym_value, original_value, sequence_number, created_at
        FROM pseudonyms
        WHERE (namespace_name, pseudonym_value) IN (
            SELECT namespace_name, pseudonym_value
            FROM pseudonyms
            GROUP BY namespace_name, pseudonym_value
            HAVING count(*) > 1
        )
        ORDER BY namespace_name, pseudonym_value, created_at;
        """;

    public sealed record NamespaceDuplicates(
        string NamespaceName,
        long DuplicatedValueCount,
        long AffectedRowCount
    );

    /// <summary>
    /// Runs the check if <see cref="MigrationId"/> is still pending, and logs what it found.
    /// </summary>
    /// <returns>
    /// Whether migrating may go ahead: true if the migration is already applied, or nothing
    /// stands in its way.
    /// </returns>
    public static async Task<bool> RunAsync(
        PseudonymContext context,
        ILogger logger,
        CancellationToken cancellationToken = default
    )
    {
        // Postgres only: SQLite is never migrated (the test suite creates its schema directly).
        if (!context.Database.IsNpgsql())
        {
            return true;
        }

        var pending = await context.Database.GetPendingMigrationsAsync(cancellationToken);
        if (!pending.Contains(MigrationId))
        {
            return true;
        }

        // A fresh database has no pseudonyms table until the first migration has run.
        var applied = await context.Database.GetAppliedMigrationsAsync(cancellationToken);
        if (!applied.Any())
        {
            return true;
        }

        logger.LogInformation(
            "Checking for pseudonyms that share a value within a namespace before {Migration} "
                + "makes them unique",
            MigrationId
        );

        var stopwatch = Stopwatch.StartNew();
        var previousTimeout = context.Database.GetCommandTimeout();
        context.Database.SetCommandTimeout(CommandTimeout);
        List<NamespaceDuplicates> found;
        try
        {
            found = await context
                .Database.SqlQueryRaw<NamespaceDuplicates>(SummaryQuery)
                .ToListAsync(cancellationToken);
        }
        finally
        {
            context.Database.SetCommandTimeout(previousTimeout);
        }

        if (found.Count == 0)
        {
            logger.LogInformation(
                "No duplicate pseudonyms found (checked in {Elapsed:0.0}s)",
                stopwatch.Elapsed.TotalSeconds
            );
            return true;
        }

        foreach (var ns in found)
        {
            logger.LogError(
                "Namespace {Namespace}: {DuplicatedValueCount} pseudonym value(s) are each stored "
                    + "for more than one original value ({AffectedRowCount} pseudonyms in total)",
                ns.NamespaceName,
                ns.DuplicatedValueCount,
                ns.AffectedRowCount
            );
        }

        logger.LogError(
            "Found {DuplicatedValueCount} duplicate pseudonym value(s) in {NamespaceCount} "
                + "namespace(s) (checked in {Elapsed:0.0}s). Migration {Migration} makes a "
                + "pseudonym unique within its namespace and cannot be applied until each of them "
                + "belongs to a single original value. No migration has been applied. A random "
                + "pseudonym generator can produce the same value twice, and this version is the "
                + "first to prevent it. Which original value keeps a duplicated pseudonym depends "
                + "on where it has been handed out, so it is not decided automatically. To list "
                + "the affected rows, run against the database:{NewLine}{Query}",
            found.Sum(ns => ns.DuplicatedValueCount),
            found.Count,
            stopwatch.Elapsed.TotalSeconds,
            MigrationId,
            Environment.NewLine,
            ListingQuery
        );

        return false;
    }
}
