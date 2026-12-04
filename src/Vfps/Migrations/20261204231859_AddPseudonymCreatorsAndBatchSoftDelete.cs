using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Vfps.Migrations;

/// <inheritdoc />
public partial class AddPseudonymCreatorsAndBatchSoftDelete : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "created_by_id",
            table: "pseudonyms",
            type: "bigint",
            nullable: true
        );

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

        migrationBuilder.CreateTable(
            name: "creators",
            columns: table => new
            {
                id = table
                    .Column<long>(type: "bigint", nullable: false)
                    .Annotation(
                        "Npgsql:ValueGenerationStrategy",
                        NpgsqlValueGenerationStrategy.IdentityByDefaultColumn
                    ),
                subject = table.Column<string>(type: "text", nullable: false),
                batch_id = table.Column<Guid>(type: "uuid", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_creators", x => x.id);
            }
        );

        migrationBuilder.CreateTable(
            name: "principals",
            columns: table => new
            {
                subject = table.Column<string>(type: "text", nullable: false),
                display_name = table.Column<string>(type: "text", nullable: false),
                last_updated_at = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: false
                ),
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_principals", x => x.subject);
            }
        );

        migrationBuilder.CreateIndex(
            name: "ix_creators_batch_id",
            table: "creators",
            column: "batch_id",
            unique: true,
            filter: "batch_id IS NOT NULL"
        );

        migrationBuilder.CreateIndex(
            name: "ix_creators_subject_direct",
            table: "creators",
            column: "subject",
            unique: true,
            filter: "batch_id IS NULL"
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "creators");

        migrationBuilder.DropTable(name: "principals");

        migrationBuilder.DropColumn(name: "created_by_id", table: "pseudonyms");

        migrationBuilder.DropColumn(name: "deleted_at", table: "pseudonymization_jobs");

        migrationBuilder.DropColumn(name: "deleted_by", table: "pseudonymization_jobs");
    }
}
