using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Dispatch.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Dispatch_NoCourierChoice : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "customer_choice",
                schema: "dispatch",
                table: "delivery_jobs",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "customer_choice_at",
                schema: "dispatch",
                table: "delivery_jobs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "customer_choice_id",
                schema: "dispatch",
                table: "delivery_jobs",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "customer_choice",
                schema: "dispatch",
                table: "delivery_jobs");

            migrationBuilder.DropColumn(
                name: "customer_choice_at",
                schema: "dispatch",
                table: "delivery_jobs");

            migrationBuilder.DropColumn(
                name: "customer_choice_id",
                schema: "dispatch",
                table: "delivery_jobs");
        }
    }
}
