using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Finance.Infrastructure.Migrations
{
    public partial class Finance_CourierCommission : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "courier_commission",
                schema: "finance",
                table: "restaurant_statements",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "courier_commission",
                schema: "finance",
                table: "restaurant_statements");
        }
    }
}
