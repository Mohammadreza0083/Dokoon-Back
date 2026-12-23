using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Payments.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Payments_PickupRefunds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_refunds_payment_id",
                schema: "payments",
                table: "refunds");

            migrationBuilder.CreateIndex(
                name: "ix_refunds_payment_id_reason",
                schema: "payments",
                table: "refunds",
                columns: new[] { "payment_id", "reason" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_refunds_payment_id_reason",
                schema: "payments",
                table: "refunds");

            migrationBuilder.CreateIndex(
                name: "ix_refunds_payment_id",
                schema: "payments",
                table: "refunds",
                column: "payment_id",
                unique: true);
        }
    }
}
