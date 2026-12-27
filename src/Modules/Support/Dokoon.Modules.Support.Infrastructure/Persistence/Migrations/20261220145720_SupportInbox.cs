using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Support.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SupportInbox : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "city_id",
                schema: "support",
                table: "tickets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "order_number",
                schema: "support",
                table: "tickets",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_tickets_city_id_is_archived_active_order",
                schema: "support",
                table: "tickets",
                columns: new[] { "city_id", "is_archived", "active_order" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_tickets_city_id_is_archived_active_order",
                schema: "support",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "city_id",
                schema: "support",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "order_number",
                schema: "support",
                table: "tickets");
        }
    }
}
