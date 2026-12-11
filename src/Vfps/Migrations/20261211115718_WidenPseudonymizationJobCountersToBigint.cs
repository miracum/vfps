using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vfps.Migrations;

/// <inheritdoc />
public partial class _20261211115718_WidenPseudonymizationJobCountersToBigint : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<long>(
            name: "unresolved_value_count",
            table: "pseudonymization_jobs",
            type: "bigint",
            nullable: false,
            oldClrType: typeof(int),
            oldType: "integer"
        );

        migrationBuilder.AlterColumn<long>(
            name: "missing_value_count",
            table: "pseudonymization_jobs",
            type: "bigint",
            nullable: false,
            oldClrType: typeof(int),
            oldType: "integer"
        );

        migrationBuilder.AlterColumn<long>(
            name: "bad_data_row_count",
            table: "pseudonymization_jobs",
            type: "bigint",
            nullable: false,
            oldClrType: typeof(int),
            oldType: "integer"
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<int>(
            name: "unresolved_value_count",
            table: "pseudonymization_jobs",
            type: "integer",
            nullable: false,
            oldClrType: typeof(long),
            oldType: "bigint"
        );

        migrationBuilder.AlterColumn<int>(
            name: "missing_value_count",
            table: "pseudonymization_jobs",
            type: "integer",
            nullable: false,
            oldClrType: typeof(long),
            oldType: "bigint"
        );

        migrationBuilder.AlterColumn<int>(
            name: "bad_data_row_count",
            table: "pseudonymization_jobs",
            type: "integer",
            nullable: false,
            oldClrType: typeof(long),
            oldType: "bigint"
        );
    }
}
