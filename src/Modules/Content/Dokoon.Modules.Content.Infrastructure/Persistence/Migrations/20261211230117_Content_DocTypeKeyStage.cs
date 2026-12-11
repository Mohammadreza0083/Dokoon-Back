using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Content.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Content_DocTypeKeyStage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "key",
                schema: "content",
                table: "doc_types",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "stage",
                schema: "content",
                table: "doc_types",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "");

            // Existing rows (if any) keep a stable key derived from their id and count as registration documents.
            migrationBuilder.Sql("UPDATE content.doc_types SET key = id::text WHERE key = '';");
            migrationBuilder.Sql("UPDATE content.doc_types SET stage = 'Registration' WHERE stage = '';");

            migrationBuilder.CreateIndex(
                name: "ix_doc_types_audience_key",
                schema: "content",
                table: "doc_types",
                columns: new[] { "audience", "key" },
                unique: true,
                filter: "key <> ''");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_doc_types_audience_key",
                schema: "content",
                table: "doc_types");

            migrationBuilder.DropColumn(
                name: "key",
                schema: "content",
                table: "doc_types");

            migrationBuilder.DropColumn(
                name: "stage",
                schema: "content",
                table: "doc_types");
        }
    }
}
