using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Finance.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Finance_PayoutAccount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "payout_account_id",
                schema: "finance",
                table: "restaurant_statements",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "payout_account_id",
                schema: "finance",
                table: "restaurant_statements");
        }
    }
}
