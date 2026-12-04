using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vfps.Migrations;

/// <inheritdoc />
public partial class AddBatchSoftDelete : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "deleted_at",
            table: "pseudonymization_jobs",
            type: "timestamp with time zone",
            nullable: true
        );

        migrationBuilder.AddColumn<string>(
            name: "deleted_by",
            table: "pseudonymization_jobs",
            type: "text",
            nullable: true
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "deleted_at", table: "pseudonymization_jobs");

        migrationBuilder.DropColumn(name: "deleted_by", table: "pseudonymization_jobs");
    }
}
