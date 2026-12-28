using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Dispatch.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Dispatch_DualPayoutApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "first_approval_reason",
                schema: "dispatch",
                table: "courier_settlements",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "first_approved_at",
                schema: "dispatch",
                table: "courier_settlements",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "first_approved_by",
                schema: "dispatch",
                table: "courier_settlements",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "first_approval_reason",
                schema: "dispatch",
                table: "courier_settlements");

            migrationBuilder.DropColumn(
                name: "first_approved_at",
                schema: "dispatch",
                table: "courier_settlements");

            migrationBuilder.DropColumn(
                name: "first_approved_by",
                schema: "dispatch",
                table: "courier_settlements");
        }
    }
}
