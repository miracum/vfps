using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vfps.Migrations
{
    /// <summary>
    /// Creates the index that used to be part of <see cref="AddSequenceNumberToPseudonyms"/>.
    /// CREATE INDEX CONCURRENTLY cannot run inside a transaction, so it lives in its own migration.
    /// Databases migrated before the split already have the index, hence IF NOT EXISTS.
    /// </summary>
    public partial class AddPseudonymSequenceNumberIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_pseudonyms_namespace_name_created_at_original_value_sequence_number
                ON pseudonyms (namespace_name, created_at, original_value, sequence_number);
                """,
                suppressTransaction: true
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_pseudonyms_namespace_name_created_at_original_value_sequence_number",
                table: "pseudonyms"
            );
        }
    }
}
