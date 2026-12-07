using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Media.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Media_PublicImageKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "public_image_key",
                schema: "media",
                table: "uploads",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "public_image_key",
                schema: "media",
                table: "uploads");
        }
    }
}
