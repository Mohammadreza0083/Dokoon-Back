using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Finance.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Finance_DualPayoutApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "first_approval_reason",
                schema: "finance",
                table: "restaurant_statements",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "first_approved_at",
                schema: "finance",
                table: "restaurant_statements",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "first_approved_by",
                schema: "finance",
                table: "restaurant_statements",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "first_approval_reason",
                schema: "finance",
                table: "restaurant_statements");

            migrationBuilder.DropColumn(
                name: "first_approved_at",
                schema: "finance",
                table: "restaurant_statements");

            migrationBuilder.DropColumn(
                name: "first_approved_by",
                schema: "finance",
                table: "restaurant_statements");
        }
    }
}
