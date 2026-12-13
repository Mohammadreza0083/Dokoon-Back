using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;

#nullable disable

namespace Dokoon.Modules.Dispatch.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Dispatch_Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "dispatch");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:postgis", ",,");

            migrationBuilder.CreateTable(
                name: "courier_presence",
                schema: "dispatch",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    online = table.Column<bool>(type: "boolean", nullable: false),
                    location = table.Column<Point>(type: "geography (point, 4326)", nullable: true),
                    located_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    fleet_id = table.Column<Guid>(type: "uuid", nullable: true),
                    active_job_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_courier_presence", x => x.user_id);
                });

            migrationBuilder.CreateTable(
                name: "delivery_jobs",
                schema: "dispatch",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    stage = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    courier_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    fleet_id = table.Column<Guid>(type: "uuid", nullable: true),
                    wave = table.Column<int>(type: "integer", nullable: false),
                    order_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    cash_order = table.Column<bool>(type: "boolean", nullable: false),
                    due_toman = table.Column<long>(type: "bigint", nullable: false),
                    earn_toman = table.Column<long>(type: "bigint", nullable: false),
                    cash_collected_toman = table.Column<long>(type: "bigint", nullable: true),
                    cash_mismatch = table.Column<bool>(type: "boolean", nullable: false),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    assigned_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    delivered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    canceled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    stuck_reported_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_delivery_jobs", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "inbox_messages",
                schema: "dispatch",
                columns: table => new
                {
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    consumer = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inbox_messages", x => new { x.message_id, x.consumer });
                });

            migrationBuilder.CreateTable(
                name: "outbox_messages",
                schema: "dispatch",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox_messages", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "delivery_issues",
                schema: "dispatch",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    job_id = table.Column<Guid>(type: "uuid", nullable: false),
                    courier_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_delivery_issues", x => x.id);
                    table.ForeignKey(
                        name: "fk_delivery_issues_delivery_jobs_job_id",
                        column: x => x.job_id,
                        principalSchema: "dispatch",
                        principalTable: "delivery_jobs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "delivery_offers",
                schema: "dispatch",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    job_id = table.Column<Guid>(type: "uuid", nullable: false),
                    courier_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    wave = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    withdrawn_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_delivery_offers", x => x.id);
                    table.ForeignKey(
                        name: "fk_delivery_offers_delivery_jobs_job_id",
                        column: x => x.job_id,
                        principalSchema: "dispatch",
                        principalTable: "delivery_jobs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_courier_presence_location",
                schema: "dispatch",
                table: "courier_presence",
                column: "location")
                .Annotation("Npgsql:IndexMethod", "gist");

            migrationBuilder.CreateIndex(
                name: "ix_delivery_issues_job_id_kind_created_at",
                schema: "dispatch",
                table: "delivery_issues",
                columns: new[] { "job_id", "kind", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_delivery_jobs_order_id",
                schema: "dispatch",
                table: "delivery_jobs",
                column: "order_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_delivery_jobs_status_opened_at",
                schema: "dispatch",
                table: "delivery_jobs",
                columns: new[] { "status", "opened_at" });

            migrationBuilder.CreateIndex(
                name: "ux_jobs_active_courier",
                schema: "dispatch",
                table: "delivery_jobs",
                column: "courier_user_id",
                unique: true,
                filter: "status = 'assigned'");

            migrationBuilder.CreateIndex(
                name: "ix_delivery_offers_courier_user_id_status_expires_at",
                schema: "dispatch",
                table: "delivery_offers",
                columns: new[] { "courier_user_id", "status", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "ix_delivery_offers_job_id_courier_user_id",
                schema: "dispatch",
                table: "delivery_offers",
                columns: new[] { "job_id", "courier_user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_occurred_at",
                schema: "dispatch",
                table: "outbox_messages",
                column: "occurred_at",
                filter: "processed_at IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "courier_presence",
                schema: "dispatch");

            migrationBuilder.DropTable(
                name: "delivery_issues",
                schema: "dispatch");

            migrationBuilder.DropTable(
                name: "delivery_offers",
                schema: "dispatch");

            migrationBuilder.DropTable(
                name: "inbox_messages",
                schema: "dispatch");

            migrationBuilder.DropTable(
                name: "outbox_messages",
                schema: "dispatch");

            migrationBuilder.DropTable(
                name: "delivery_jobs",
                schema: "dispatch");
        }
    }
}
