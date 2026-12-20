using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Notifications.Infrastructure.Persistence.Migrations;

public partial class Notifications_RefundAmount : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "refund_amount_toman",
            schema: "notifications",
            table: "notifications",
            type: "bigint",
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "refund_amount_toman", schema: "notifications", table: "notifications");
    }
}
