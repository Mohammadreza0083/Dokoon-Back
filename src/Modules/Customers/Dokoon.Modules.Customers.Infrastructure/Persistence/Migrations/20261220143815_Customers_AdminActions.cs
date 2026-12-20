using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Customers.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Customers_AdminActions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "order_blocked",
                schema: "customers",
                table: "profiles",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "order_blocked_until",
                schema: "customers",
                table: "profiles",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "admin_actions",
                schema: "customers",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    previously_blocked = table.Column<bool>(type: "boolean", nullable: true),
                    blocked_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_admin_actions", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_admin_actions_customer_id",
                schema: "customers",
                table: "admin_actions",
                column: "customer_id",
                unique: true,
                filter: "action = 'CUSTOMER_DELETION_REQUESTED'");

            migrationBuilder.Sql("REVOKE UPDATE, DELETE, TRUNCATE ON TABLE customers.admin_actions FROM dokoon_app");

            migrationBuilder.CreateIndex(
                name: "ix_admin_actions_customer_id_occurred_at",
                schema: "customers",
                table: "admin_actions",
                columns: new[] { "customer_id", "occurred_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "admin_actions",
                schema: "customers");

            migrationBuilder.DropColumn(
                name: "order_blocked",
                schema: "customers",
                table: "profiles");

            migrationBuilder.DropColumn(
                name: "order_blocked_until",
                schema: "customers",
                table: "profiles");
        }
    }
}
