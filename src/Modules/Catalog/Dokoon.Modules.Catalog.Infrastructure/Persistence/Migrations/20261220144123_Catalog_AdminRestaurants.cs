using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Catalog.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Catalog_AdminRestaurants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "commission_rate_override",
                schema: "catalog",
                table: "restaurants",
                type: "numeric(4,1)",
                precision: 4,
                scale: 1,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "debt_cap_override",
                schema: "catalog",
                table: "restaurants",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "forced_closed_until",
                schema: "catalog",
                table: "restaurants",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "photo_submitted_at",
                schema: "catalog",
                table: "foods",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "reviewed_photo_upload_id",
                schema: "catalog",
                table: "foods",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "commission_rate_override",
                schema: "catalog",
                table: "restaurants");

            migrationBuilder.DropColumn(
                name: "debt_cap_override",
                schema: "catalog",
                table: "restaurants");

            migrationBuilder.DropColumn(
                name: "forced_closed_until",
                schema: "catalog",
                table: "restaurants");

            migrationBuilder.DropColumn(
                name: "photo_submitted_at",
                schema: "catalog",
                table: "foods");

            migrationBuilder.DropColumn(
                name: "reviewed_photo_upload_id",
                schema: "catalog",
                table: "foods");
        }
    }
}
