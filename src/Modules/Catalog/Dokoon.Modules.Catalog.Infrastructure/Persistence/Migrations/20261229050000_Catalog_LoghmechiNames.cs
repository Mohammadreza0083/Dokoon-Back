using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Catalog.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Catalog_LoghmechiNames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "fallback_to_dokoon",
                schema: "catalog",
                table: "restaurants",
                newName: "fallback_to_loghmechi");

            migrationBuilder.AlterColumn<string>(
                name: "default_courier",
                schema: "catalog",
                table: "restaurants",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "loghmechi",
                oldClrType: typeof(string),
                oldType: "character varying(16)",
                oldMaxLength: 16,
                oldDefaultValue: "dokoon");
            migrationBuilder.Sql("UPDATE catalog.restaurants SET default_courier = 'loghmechi' WHERE default_courier = 'dokoon'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "fallback_to_loghmechi",
                schema: "catalog",
                table: "restaurants",
                newName: "fallback_to_dokoon");

            migrationBuilder.AlterColumn<string>(
                name: "default_courier",
                schema: "catalog",
                table: "restaurants",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "dokoon",
                oldClrType: typeof(string),
                oldType: "character varying(16)",
                oldMaxLength: 16,
                oldDefaultValue: "loghmechi");
            migrationBuilder.Sql("UPDATE catalog.restaurants SET default_courier = 'dokoon' WHERE default_courier = 'loghmechi'");
        }
    }
}
