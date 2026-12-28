using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Onboarding.Infrastructure.Persistence.Migrations
{
    public partial class Onboarding_CourierCommission : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "commission_rate",
                schema: "onboarding",
                table: "fleets",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "commission_reason",
                schema: "onboarding",
                table: "fleets",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "commission_rate",
                schema: "onboarding",
                table: "fleets");

            migrationBuilder.DropColumn(
                name: "commission_reason",
                schema: "onboarding",
                table: "fleets");
        }
    }
}
