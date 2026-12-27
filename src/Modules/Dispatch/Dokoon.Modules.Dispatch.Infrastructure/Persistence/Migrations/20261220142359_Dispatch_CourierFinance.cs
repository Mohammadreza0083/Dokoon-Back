using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Dispatch.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Dispatch_CourierFinance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "courier_settlements",
                schema: "dispatch",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    beneficiary_id = table.Column<Guid>(type: "uuid", nullable: false),
                    is_fleet = table.Column<bool>(type: "boolean", nullable: false),
                    period_start = table.Column<DateOnly>(type: "date", nullable: false),
                    period_end = table.Column<DateOnly>(type: "date", nullable: false),
                    amount = table.Column<long>(type: "bigint", nullable: false),
                    sheba_masked = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    paid_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_courier_settlements", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "courier_settlement_deliveries",
                schema: "dispatch",
                columns: table => new
                {
                    delivery_job_id = table.Column<Guid>(type: "uuid", nullable: false),
                    settlement_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_courier_settlement_deliveries", x => x.delivery_job_id);
                    table.ForeignKey(
                        name: "fk_courier_settlement_deliveries_courier_settlements_settlemen",
                        column: x => x.settlement_id,
                        principalSchema: "dispatch",
                        principalTable: "courier_settlements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_courier_settlement_deliveries_delivery_jobs_delivery_job_id",
                        column: x => x.delivery_job_id,
                        principalSchema: "dispatch",
                        principalTable: "delivery_jobs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_delivery_jobs_courier_user_id_delivered_at",
                schema: "dispatch",
                table: "delivery_jobs",
                columns: new[] { "courier_user_id", "delivered_at" },
                filter: "status = 'delivered'");

            migrationBuilder.CreateIndex(
                name: "ix_courier_settlement_deliveries_settlement_id",
                schema: "dispatch",
                table: "courier_settlement_deliveries",
                column: "settlement_id");

            migrationBuilder.CreateIndex(
                name: "ix_courier_settlements_beneficiary_id_is_fleet_period_start",
                schema: "dispatch",
                table: "courier_settlements",
                columns: new[] { "beneficiary_id", "is_fleet", "period_start" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "courier_settlement_deliveries",
                schema: "dispatch");

            migrationBuilder.DropTable(
                name: "courier_settlements",
                schema: "dispatch");

            migrationBuilder.DropIndex(
                name: "ix_delivery_jobs_courier_user_id_delivered_at",
                schema: "dispatch",
                table: "delivery_jobs");
        }
    }
}
