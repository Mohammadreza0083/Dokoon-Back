using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Ordering.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Ordering_AdminOrderOperations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "resolution_reason",
                schema: "ordering",
                table: "order_reports",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "resolved_at",
                schema: "ordering",
                table: "order_reports",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "admin_order_calls",
                schema: "ordering",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    party = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    outcome = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_admin_order_calls", x => x.id);
                    table.ForeignKey(
                        name: "fk_admin_order_calls_orders_order_id",
                        column: x => x.order_id,
                        principalSchema: "ordering",
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_order_reports_at_id",
                schema: "ordering",
                table: "order_reports",
                columns: new[] { "at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_admin_order_calls_order_id_at_id",
                schema: "ordering",
                table: "admin_order_calls",
                columns: new[] { "order_id", "at", "id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "admin_order_calls",
                schema: "ordering");

            migrationBuilder.DropIndex(
                name: "ix_order_reports_at_id",
                schema: "ordering",
                table: "order_reports");

            migrationBuilder.DropColumn(
                name: "resolution_reason",
                schema: "ordering",
                table: "order_reports");

            migrationBuilder.DropColumn(
                name: "resolved_at",
                schema: "ordering",
                table: "order_reports");
        }
    }
}
