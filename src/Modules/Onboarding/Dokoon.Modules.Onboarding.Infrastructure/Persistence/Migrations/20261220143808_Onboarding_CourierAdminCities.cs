using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Onboarding.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Onboarding_CourierAdminCities : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "city_id",
                schema: "onboarding",
                table: "fleets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "city_id",
                schema: "onboarding",
                table: "couriers",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_restaurant_applications_city_id",
                schema: "onboarding",
                table: "restaurant_applications",
                column: "city_id");

            migrationBuilder.CreateIndex(
                name: "ix_fleets_city_id",
                schema: "onboarding",
                table: "fleets",
                column: "city_id");

            migrationBuilder.CreateIndex(
                name: "ix_couriers_city_id",
                schema: "onboarding",
                table: "couriers",
                column: "city_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_restaurant_applications_city_id",
                schema: "onboarding",
                table: "restaurant_applications");

            migrationBuilder.DropIndex(
                name: "ix_fleets_city_id",
                schema: "onboarding",
                table: "fleets");

            migrationBuilder.DropIndex(
                name: "ix_couriers_city_id",
                schema: "onboarding",
                table: "couriers");

            migrationBuilder.DropColumn(
                name: "city_id",
                schema: "onboarding",
                table: "fleets");

            migrationBuilder.DropColumn(
                name: "city_id",
                schema: "onboarding",
                table: "couriers");
        }
    }
}
