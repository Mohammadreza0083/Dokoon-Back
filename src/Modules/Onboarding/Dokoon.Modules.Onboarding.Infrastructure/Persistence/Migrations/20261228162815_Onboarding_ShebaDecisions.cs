using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Onboarding.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Onboarding_ShebaDecisions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "decided_by",
                schema: "onboarding",
                table: "sheba_change_requests",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "decision_reason",
                schema: "onboarding",
                table: "sheba_change_requests",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "previous_sheba",
                schema: "onboarding",
                table: "sheba_change_requests",
                type: "character varying(34)",
                maxLength: 34,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_sheba_change_requests_status_requested_at_id",
                schema: "onboarding",
                table: "sheba_change_requests",
                columns: new[] { "status", "requested_at", "id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_sheba_change_requests_status_requested_at_id",
                schema: "onboarding",
                table: "sheba_change_requests");

            migrationBuilder.DropColumn(
                name: "decided_by",
                schema: "onboarding",
                table: "sheba_change_requests");

            migrationBuilder.DropColumn(
                name: "decision_reason",
                schema: "onboarding",
                table: "sheba_change_requests");

            migrationBuilder.DropColumn(
                name: "previous_sheba",
                schema: "onboarding",
                table: "sheba_change_requests");
        }
    }
}
