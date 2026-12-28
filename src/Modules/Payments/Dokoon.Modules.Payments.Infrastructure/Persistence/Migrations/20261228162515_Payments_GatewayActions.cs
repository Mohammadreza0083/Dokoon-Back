using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Payments.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Payments_GatewayActions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "activated_at",
                schema: "payments",
                table: "gateway_settings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "archived_at",
                schema: "payments",
                table: "gateway_settings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_default",
                schema: "payments",
                table: "gateway_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "tested_credential",
                schema: "payments",
                table: "gateway_settings",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "gateway_action_revisions",
                schema: "payments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_key = table.Column<Guid>(type: "uuid", nullable: false),
                    gateway_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ip_address = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    previous_status = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    response_json = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gateway_action_revisions", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_gateway_settings_is_default",
                schema: "payments",
                table: "gateway_settings",
                column: "is_default",
                unique: true,
                filter: "is_default");

            migrationBuilder.AddCheckConstraint(
                name: "ck_gateway_settings_state",
                schema: "payments",
                table: "gateway_settings",
                sql: "(NOT is_default OR enabled) AND (archived_at IS NULL OR NOT enabled)");

            migrationBuilder.CreateIndex(
                name: "ix_gateway_action_revisions_actor_user_id_request_key",
                schema: "payments",
                table: "gateway_action_revisions",
                columns: new[] { "actor_user_id", "request_key" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "gateway_action_revisions",
                schema: "payments");

            migrationBuilder.DropIndex(
                name: "ix_gateway_settings_is_default",
                schema: "payments",
                table: "gateway_settings");

            migrationBuilder.DropCheckConstraint(
                name: "ck_gateway_settings_state",
                schema: "payments",
                table: "gateway_settings");

            migrationBuilder.DropColumn(
                name: "activated_at",
                schema: "payments",
                table: "gateway_settings");

            migrationBuilder.DropColumn(
                name: "archived_at",
                schema: "payments",
                table: "gateway_settings");

            migrationBuilder.DropColumn(
                name: "is_default",
                schema: "payments",
                table: "gateway_settings");

            migrationBuilder.DropColumn(
                name: "tested_credential",
                schema: "payments",
                table: "gateway_settings");
        }
    }
}
