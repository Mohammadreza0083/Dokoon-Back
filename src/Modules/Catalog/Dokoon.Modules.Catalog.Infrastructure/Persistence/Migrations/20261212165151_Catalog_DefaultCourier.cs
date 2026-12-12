using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Catalog.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Catalog_DefaultCourier : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "default_courier",
                schema: "catalog",
                table: "restaurants",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "dokoon");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "default_courier",
                schema: "catalog",
                table: "restaurants");
        }
    }
}
