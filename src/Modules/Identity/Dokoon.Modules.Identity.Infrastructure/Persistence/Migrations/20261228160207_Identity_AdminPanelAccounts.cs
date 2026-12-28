using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Identity_AdminPanelAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "display_name",
                schema: "identity",
                table: "admin_users",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "email",
                schema: "identity",
                table: "admin_users",
                type: "character varying(254)",
                maxLength: 254,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "panel_city_id",
                schema: "identity",
                table: "admin_users",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "panel_role",
                schema: "identity",
                table: "admin_users",
                type: "character varying(8)",
                maxLength: 8,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_admin_users_email",
                schema: "identity",
                table: "admin_users",
                column: "email",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_admin_users_panel_role",
                schema: "identity",
                table: "admin_users",
                sql: "(panel_role IS NULL AND panel_city_id IS NULL) OR (panel_role = 'super' AND panel_city_id IS NULL) OR (panel_role = 'city' AND panel_city_id IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_admin_users_email",
                schema: "identity",
                table: "admin_users");

            migrationBuilder.DropCheckConstraint(
                name: "ck_admin_users_panel_role",
                schema: "identity",
                table: "admin_users");

            migrationBuilder.DropColumn(
                name: "display_name",
                schema: "identity",
                table: "admin_users");

            migrationBuilder.DropColumn(
                name: "email",
                schema: "identity",
                table: "admin_users");

            migrationBuilder.DropColumn(
                name: "panel_city_id",
                schema: "identity",
                table: "admin_users");

            migrationBuilder.DropColumn(
                name: "panel_role",
                schema: "identity",
                table: "admin_users");
        }
    }
}
