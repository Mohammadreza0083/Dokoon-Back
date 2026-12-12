using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Onboarding.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Onboarding_Couriers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "couriers",
                schema: "onboarding",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fleet_id = table.Column<Guid>(type: "uuid", nullable: true),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    national_id = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    plate = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    vehicle_type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    sheba = table.Column<string>(type: "character varying(34)", maxLength: 34, nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    reject_reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    is_active_in_fleet = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_couriers", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_couriers_fleet_id",
                schema: "onboarding",
                table: "couriers",
                column: "fleet_id");

            migrationBuilder.CreateIndex(
                name: "ix_couriers_user_id",
                schema: "onboarding",
                table: "couriers",
                column: "user_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "couriers",
                schema: "onboarding");
        }
    }
}
