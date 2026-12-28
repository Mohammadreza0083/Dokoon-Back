using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Catalog.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Catalog_OwnCourierAvailability : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "fallback_to_dokoon",
                schema: "catalog",
                table: "restaurants",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<long>(
                name: "own_courier_fee",
                schema: "catalog",
                table: "restaurants",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "own_courier_radius_km",
                schema: "catalog",
                table: "restaurants",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "own_courier_unavailable_until",
                schema: "catalog",
                table: "restaurants",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "fallback_to_dokoon",
                schema: "catalog",
                table: "restaurants");

            migrationBuilder.DropColumn(
                name: "own_courier_fee",
                schema: "catalog",
                table: "restaurants");

            migrationBuilder.DropColumn(
                name: "own_courier_radius_km",
                schema: "catalog",
                table: "restaurants");

            migrationBuilder.DropColumn(
                name: "own_courier_unavailable_until",
                schema: "catalog",
                table: "restaurants");
        }
    }
}
