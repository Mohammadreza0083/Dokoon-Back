using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Ordering.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Ordering_OnlinePayment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "paid_payment_id",
                schema: "ordering",
                table: "orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "payment_deadline",
                schema: "ordering",
                table: "orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_orders_payment_deadline",
                schema: "ordering",
                table: "orders",
                column: "payment_deadline",
                filter: "status = 'PendingPayment'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_orders_payment_deadline",
                schema: "ordering",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "paid_payment_id",
                schema: "ordering",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "payment_deadline",
                schema: "ordering",
                table: "orders");
        }
    }
}
