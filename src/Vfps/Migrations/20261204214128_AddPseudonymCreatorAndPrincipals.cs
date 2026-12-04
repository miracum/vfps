using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vfps.Migrations;

/// <inheritdoc />
public partial class AddPseudonymCreatorAndPrincipals : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "created_by",
            table: "pseudonyms",
            type: "text",
            nullable: true
        );

        migrationBuilder.AddColumn<Guid>(
            name: "created_by_batch_id",
            table: "pseudonyms",
            type: "uuid",
            nullable: true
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
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "principals");

        migrationBuilder.DropColumn(name: "created_by", table: "pseudonyms");

        migrationBuilder.DropColumn(name: "created_by_batch_id", table: "pseudonyms");
    }
}
