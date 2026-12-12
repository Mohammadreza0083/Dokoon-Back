using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Ordering.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Ordering_CustomerOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "order_ratings",
                schema: "ordering",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    restaurant_stars = table.Column<int>(type: "integer", nullable: false),
                    courier_stars = table.Column<int>(type: "integer", nullable: true),
                    text = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_order_ratings", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "order_reports",
                schema: "ordering",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    text = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    photo_upload_ids = table.Column<string>(type: "jsonb", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_order_reports", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_order_ratings_order_id",
                schema: "ordering",
                table: "order_ratings",
                column: "order_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_order_ratings_user_id",
                schema: "ordering",
                table: "order_ratings",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_reports_order_id",
                schema: "ordering",
                table: "order_reports",
                column: "order_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "order_ratings",
                schema: "ordering");

            migrationBuilder.DropTable(
                name: "order_reports",
                schema: "ordering");
        }
    }
}
