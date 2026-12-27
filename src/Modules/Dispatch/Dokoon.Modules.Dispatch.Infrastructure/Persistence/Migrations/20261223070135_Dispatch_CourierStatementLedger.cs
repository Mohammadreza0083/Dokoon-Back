using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Dispatch.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Dispatch_CourierStatementLedger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_courier_settlements_beneficiary_id_is_fleet_period_start",
                schema: "dispatch",
                table: "courier_settlements");

            migrationBuilder.AddColumn<long>(
                name: "cash_collected",
                schema: "dispatch",
                table: "courier_settlements",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<Guid>(
                name: "city_id",
                schema: "dispatch",
                table: "courier_settlements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "confirmation_reason",
                schema: "dispatch",
                table: "courier_settlements",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "delivery_count",
                schema: "dispatch",
                table: "courier_settlements",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<long>(
                name: "earnings",
                schema: "dispatch",
                table: "courier_settlements",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<string>(
                name: "freeze_reason",
                schema: "dispatch",
                table: "courier_settlements",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "frozen_at",
                schema: "dispatch",
                table: "courier_settlements",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "frozen_by",
                schema: "dispatch",
                table: "courier_settlements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "paid_by",
                schema: "dispatch",
                table: "courier_settlements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "cash_collected",
                schema: "dispatch",
                table: "courier_settlement_deliveries",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "earnings",
                schema: "dispatch",
                table: "courier_settlement_deliveries",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_courier_settlements_beneficiary_id_is_fleet_period_start",
                schema: "dispatch",
                table: "courier_settlements",
                columns: new[] { "beneficiary_id", "is_fleet", "period_start" },
                unique: true,
                filter: "city_id IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_courier_settlements_city_id_period_start_id",
                schema: "dispatch",
                table: "courier_settlements",
                columns: new[] { "city_id", "period_start", "id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_courier_settlements_beneficiary_id_is_fleet_period_start",
                schema: "dispatch",
                table: "courier_settlements");

            migrationBuilder.DropIndex(
                name: "ix_courier_settlements_city_id_period_start_id",
                schema: "dispatch",
                table: "courier_settlements");

            migrationBuilder.DropColumn(
                name: "cash_collected",
                schema: "dispatch",
                table: "courier_settlements");

            migrationBuilder.DropColumn(
                name: "city_id",
                schema: "dispatch",
                table: "courier_settlements");

            migrationBuilder.DropColumn(
                name: "confirmation_reason",
                schema: "dispatch",
                table: "courier_settlements");

            migrationBuilder.DropColumn(
                name: "delivery_count",
                schema: "dispatch",
                table: "courier_settlements");

            migrationBuilder.DropColumn(
                name: "earnings",
                schema: "dispatch",
                table: "courier_settlements");

            migrationBuilder.DropColumn(
                name: "freeze_reason",
                schema: "dispatch",
                table: "courier_settlements");

            migrationBuilder.DropColumn(
                name: "frozen_at",
                schema: "dispatch",
                table: "courier_settlements");

            migrationBuilder.DropColumn(
                name: "frozen_by",
                schema: "dispatch",
                table: "courier_settlements");

            migrationBuilder.DropColumn(
                name: "paid_by",
                schema: "dispatch",
                table: "courier_settlements");

            migrationBuilder.DropColumn(
                name: "cash_collected",
                schema: "dispatch",
                table: "courier_settlement_deliveries");

            migrationBuilder.DropColumn(
                name: "earnings",
                schema: "dispatch",
                table: "courier_settlement_deliveries");

            migrationBuilder.CreateIndex(
                name: "ix_courier_settlements_beneficiary_id_is_fleet_period_start",
                schema: "dispatch",
                table: "courier_settlements",
                columns: new[] { "beneficiary_id", "is_fleet", "period_start" },
                unique: true);
        }
    }
}
