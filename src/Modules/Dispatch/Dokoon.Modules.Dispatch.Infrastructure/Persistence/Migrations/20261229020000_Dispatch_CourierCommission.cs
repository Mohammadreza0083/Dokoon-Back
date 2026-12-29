using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Dispatch.Infrastructure.Persistence.Migrations
{
    public partial class Dispatch_CourierCommission : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "commission_rate",
                schema: "dispatch",
                table: "delivery_jobs",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "commission_toman",
                schema: "dispatch",
                table: "delivery_jobs",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "delivery_fee_toman",
                schema: "dispatch",
                table: "delivery_jobs",
                type: "bigint",
                nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "commission_rate",
                schema: "dispatch",
                table: "delivery_jobs");

            migrationBuilder.DropColumn(
                name: "commission_toman",
                schema: "dispatch",
                table: "delivery_jobs");

            migrationBuilder.DropColumn(
                name: "delivery_fee_toman",
                schema: "dispatch",
                table: "delivery_jobs");
        }
    }
}
