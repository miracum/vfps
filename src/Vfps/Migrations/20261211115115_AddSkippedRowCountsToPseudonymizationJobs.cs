using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vfps.Migrations;

/// <inheritdoc />
public partial class _20261211115115_AddSkippedRowCountsToPseudonymizationJobs : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "skipped_row_counts",
            table: "pseudonymization_jobs",
            type: "jsonb",
            nullable: false,
            defaultValue: "{}"
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "skipped_row_counts", table: "pseudonymization_jobs");
    }
}
