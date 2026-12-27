using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Finance.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Finance_Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "finance");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:postgis", ",,");

            migrationBuilder.CreateTable(
                name: "restaurant_statements",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    restaurant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    city_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    frozen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    frozen_by = table.Column<Guid>(type: "uuid", nullable: false),
                    freeze_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    order_count = table.Column<int>(type: "integer", nullable: false),
                    gross_total = table.Column<long>(type: "bigint", nullable: false),
                    commission_rate = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    commission = table.Column<long>(type: "bigint", nullable: false),
                    online_sales = table.Column<long>(type: "bigint", nullable: false),
                    cash_sales = table.Column<long>(type: "bigint", nullable: false),
                    courier_fees = table.Column<long>(type: "bigint", nullable: false),
                    restaurant_cash = table.Column<long>(type: "bigint", nullable: false),
                    debt_carried_in = table.Column<long>(type: "bigint", nullable: false),
                    net = table.Column<long>(type: "bigint", nullable: false),
                    paid_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    paid_by = table.Column<Guid>(type: "uuid", nullable: true),
                    payout_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_restaurant_statements", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "statement_orders",
                schema: "finance",
                columns: table => new
                {
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    statement_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_statement_orders", x => x.order_id);
                    table.ForeignKey(
                        name: "fk_statement_orders_restaurant_statements_statement_id",
                        column: x => x.statement_id,
                        principalSchema: "finance",
                        principalTable: "restaurant_statements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_restaurant_statements_city_id_frozen_at",
                schema: "finance",
                table: "restaurant_statements",
                columns: new[] { "city_id", "frozen_at" });

            migrationBuilder.CreateIndex(
                name: "ix_restaurant_statements_restaurant_id_city_id_frozen_at",
                schema: "finance",
                table: "restaurant_statements",
                columns: new[] { "restaurant_id", "city_id", "frozen_at" });

            migrationBuilder.CreateIndex(
                name: "ix_statement_orders_statement_id",
                schema: "finance",
                table: "statement_orders",
                column: "statement_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "statement_orders",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "restaurant_statements",
                schema: "finance");
        }
    }
}
