using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Payments.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Payments_BrowserGatewayPresentation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "display_name",
                schema: "payments",
                table: "gateway_settings",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "fee_percent",
                schema: "payments",
                table: "gateway_settings",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "requires_connection_test",
                schema: "payments",
                table: "gateway_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "gateway_presentation_revisions",
                schema: "payments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_key = table.Column<Guid>(type: "uuid", nullable: false),
                    gateway_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: true),
                    provider = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    ip_address = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    previous_name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    previous_fee = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    response_json = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gateway_presentation_revisions", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_gateway_presentation_revisions_actor_user_id_request_key",
                schema: "payments",
                table: "gateway_presentation_revisions",
                columns: new[] { "actor_user_id", "request_key" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "gateway_presentation_revisions",
                schema: "payments");

            migrationBuilder.DropColumn(
                name: "display_name",
                schema: "payments",
                table: "gateway_settings");

            migrationBuilder.DropColumn(
                name: "fee_percent",
                schema: "payments",
                table: "gateway_settings");

            migrationBuilder.DropColumn(
                name: "requires_connection_test",
                schema: "payments",
                table: "gateway_settings");
        }
    }
}
