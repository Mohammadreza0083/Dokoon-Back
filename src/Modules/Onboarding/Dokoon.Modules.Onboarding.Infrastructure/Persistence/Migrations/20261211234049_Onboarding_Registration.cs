using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Onboarding.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Onboarding_Registration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "partner_documents",
                schema: "onboarding",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    doc_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                    upload_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    reject_reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    expires_at = table.Column<DateOnly>(type: "date", nullable: true),
                    last_expiry_notice = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_partner_documents", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "restaurant_applications",
                schema: "onboarding",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    manager_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    address_text = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    lat = table.Column<double>(type: "double precision", nullable: false),
                    lng = table.Column<double>(type: "double precision", nullable: false),
                    city_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sheba = table.Column<string>(type: "character varying(34)", maxLength: 34, nullable: false),
                    allow_cash = table.Column<bool>(type: "boolean", nullable: false),
                    reject_reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_restaurant_applications", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_partner_documents_owner_user_id_kind_doc_type_id",
                schema: "onboarding",
                table: "partner_documents",
                columns: new[] { "owner_user_id", "kind", "doc_type_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_partner_documents_status_expires_at",
                schema: "onboarding",
                table: "partner_documents",
                columns: new[] { "status", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "ix_restaurant_applications_manager_user_id",
                schema: "onboarding",
                table: "restaurant_applications",
                column: "manager_user_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "partner_documents",
                schema: "onboarding");

            migrationBuilder.DropTable(
                name: "restaurant_applications",
                schema: "onboarding");
        }
    }
}
