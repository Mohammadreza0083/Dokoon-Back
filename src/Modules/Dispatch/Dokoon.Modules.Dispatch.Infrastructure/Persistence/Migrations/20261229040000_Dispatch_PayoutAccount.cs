using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Dispatch.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Dispatch_PayoutAccount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "payout_account_id",
                schema: "dispatch",
                table: "courier_settlements",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "payout_account_id",
                schema: "dispatch",
                table: "courier_settlements");
        }
    }
}
