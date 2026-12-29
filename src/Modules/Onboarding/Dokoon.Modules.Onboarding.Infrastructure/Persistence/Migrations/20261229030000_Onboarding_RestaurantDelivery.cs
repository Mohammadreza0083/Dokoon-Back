using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Onboarding.Infrastructure.Persistence.Migrations
{
    public partial class Onboarding_RestaurantDelivery : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "delivery_provider", schema: "onboarding", table: "restaurant_applications",
                type: "character varying(16)", maxLength: 16, nullable: true);
            migrationBuilder.AddColumn<long>(
                name: "own_courier_fee", schema: "onboarding", table: "restaurant_applications",
                type: "bigint", nullable: true);
            migrationBuilder.AddColumn<double>(
                name: "own_courier_radius_km", schema: "onboarding", table: "restaurant_applications",
                type: "double precision", nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "delivery_provider", schema: "onboarding", table: "restaurant_applications");
            migrationBuilder.DropColumn(name: "own_courier_fee", schema: "onboarding", table: "restaurant_applications");
            migrationBuilder.DropColumn(name: "own_courier_radius_km", schema: "onboarding", table: "restaurant_applications");
        }
    }
}
