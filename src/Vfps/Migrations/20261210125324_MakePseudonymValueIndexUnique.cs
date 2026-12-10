using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vfps.Migrations;

/// <inheritdoc />
public partial class MakePseudonymValueIndexUnique : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder
            .DropIndex(name: "ix_pseudonyms_namespace_name_pseudonym_value", table: "pseudonyms")
            .Annotation("Npgsql:CreatedConcurrently", true);

        migrationBuilder
            .CreateIndex(
                name: "ix_pseudonyms_namespace_name_pseudonym_value",
                table: "pseudonyms",
                columns: new[] { "namespace_name", "pseudonym_value" },
                unique: true
            )
            .Annotation("Npgsql:CreatedConcurrently", true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder
            .DropIndex(name: "ix_pseudonyms_namespace_name_pseudonym_value", table: "pseudonyms")
            .Annotation("Npgsql:CreatedConcurrently", true);

        migrationBuilder
            .CreateIndex(
                name: "ix_pseudonyms_namespace_name_pseudonym_value",
                table: "pseudonyms",
                columns: new[] { "namespace_name", "pseudonym_value" }
            )
            .Annotation("Npgsql:CreatedConcurrently", true);
    }
}
