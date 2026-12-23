using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Dispatch.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Dispatch_ScheduledCourierWaves : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_delivery_offers_job_id_courier_user_id",
                schema: "dispatch",
                table: "delivery_offers");

            migrationBuilder.AddColumn<Guid>(
                name: "dispatch_city_id",
                schema: "dispatch",
                table: "delivery_jobs",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "first_cycle_exhausted_at",
                schema: "dispatch",
                table: "delivery_jobs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "search_due_at",
                schema: "dispatch",
                table: "delivery_jobs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "search_started_at",
                schema: "dispatch",
                table: "delivery_jobs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "wave_ends_at",
                schema: "dispatch",
                table: "delivery_jobs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "wave_policy_revisions",
                schema: "dispatch",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    previous_policy_json = table.Column<string>(type: "jsonb", nullable: false),
                    policy_json = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_wave_policy_revisions", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_delivery_offers_job_id_courier_user_id_wave",
                schema: "dispatch",
                table: "delivery_offers",
                columns: new[] { "job_id", "courier_user_id", "wave" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_wave_policy_revisions_at_id",
                schema: "dispatch",
                table: "wave_policy_revisions",
                columns: new[] { "at", "id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "wave_policy_revisions",
                schema: "dispatch");

            migrationBuilder.DropIndex(
                name: "ix_delivery_offers_job_id_courier_user_id_wave",
                schema: "dispatch",
                table: "delivery_offers");

            migrationBuilder.DropColumn(
                name: "dispatch_city_id",
                schema: "dispatch",
                table: "delivery_jobs");

            migrationBuilder.DropColumn(
                name: "first_cycle_exhausted_at",
                schema: "dispatch",
                table: "delivery_jobs");

            migrationBuilder.DropColumn(
                name: "search_due_at",
                schema: "dispatch",
                table: "delivery_jobs");

            migrationBuilder.DropColumn(
                name: "search_started_at",
                schema: "dispatch",
                table: "delivery_jobs");

            migrationBuilder.DropColumn(
                name: "wave_ends_at",
                schema: "dispatch",
                table: "delivery_jobs");

            migrationBuilder.CreateIndex(
                name: "ix_delivery_offers_job_id_courier_user_id",
                schema: "dispatch",
                table: "delivery_offers",
                columns: new[] { "job_id", "courier_user_id" },
                unique: true);
        }
    }
}
