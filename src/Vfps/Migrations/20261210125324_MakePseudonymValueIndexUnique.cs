using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vfps.Migrations;

/// <summary>
/// Makes ix_pseudonyms_namespace_name_pseudonym_value unique: a pseudonym identifies exactly one
/// original value in its namespace.
/// </summary>
/// <remarks>
/// <para>
/// Raw SQL rather than the DropIndex/CreateIndex pair EF generates for this, which drops the old
/// index first and then builds the new one concurrently: on a large table that leaves every
/// reverse lookup without an index for the whole build, and a build that fails - on a duplicate
/// pseudonym, most likely - leaves no usable index at all. Instead the unique index is built
/// concurrently next to the old one, under a temporary name, and only then swapped in.
/// </para>
/// <para>
/// Safe to re-run after a failure at any step. A failed concurrent build leaves an INVALID index
/// behind, which the first statement drops; the old index stays in place throughout, so the cost
/// of a failure is a rebuild, never a missing index. The swap is one transaction, so there is no
/// point at which neither index exists, nor two under the same name.
/// </para>
/// <para>
/// The build fails if a pseudonym value is already stored for more than one original value. The
/// `migrate` command checks for that first (see <c>PseudonymValueDuplicateCheck</c>) and stops
/// with a description of what it found; instances of the previous version still writing during
/// the build can add one after the check, in which case the build fails here and the migration
/// is re-run once that row is resolved.
/// </para>
/// </remarks>
public partial class MakePseudonymValueIndexUnique : Migration
{
    private const string IndexName = "ix_pseudonyms_namespace_name_pseudonym_value";

    // 63 characters at most, Postgres' identifier limit - a longer name is silently truncated,
    // and the rename below would then refer to an index that doesn't exist.
    private const string BuildingIndexName =
        "ix_pseudonyms_namespace_name_pseudonym_value_building";

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) =>
        SwapIndex(migrationBuilder, unique: true);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        SwapIndex(migrationBuilder, unique: false);

    private static void SwapIndex(MigrationBuilder migrationBuilder, bool unique)
    {
        // CONCURRENTLY can't run inside a transaction, hence suppressTransaction. Dropping a
        // leftover of an earlier attempt also throws away one that was built successfully but
        // never swapped in: that window is a single statement wide, and rebuilding is cheaper
        // than telling the two apart from SQL that can't branch around a concurrent build.
        migrationBuilder.Sql(
            $"DROP INDEX CONCURRENTLY IF EXISTS {BuildingIndexName};",
            suppressTransaction: true
        );

        migrationBuilder.Sql(
            $"CREATE {(unique ? "UNIQUE " : "")}INDEX CONCURRENTLY {BuildingIndexName} "
                + "ON pseudonyms (namespace_name, pseudonym_value);",
            suppressTransaction: true
        );

        // A plain DROP INDEX takes an ACCESS EXCLUSIVE lock on the table, unlike a concurrent
        // one - but only for as long as it takes to drop the index and rename the other, and it
        // has to be a plain one to share a transaction with the rename. The lock timeout keeps it
        // from queueing every other query on the table behind a long-running one while it waits:
        // past it the migration fails, nothing has changed, and a re-run tries again.
        migrationBuilder.Sql(
            $"""
            SET LOCAL lock_timeout = '10s';
            DROP INDEX {IndexName};
            ALTER INDEX {BuildingIndexName} RENAME TO {IndexName};
            """
        );
    }
}
