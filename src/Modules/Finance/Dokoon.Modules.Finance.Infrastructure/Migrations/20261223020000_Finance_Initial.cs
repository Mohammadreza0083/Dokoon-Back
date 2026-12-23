using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Dokoon.Modules.Finance.Infrastructure.Migrations;

[DbContext(typeof(FinanceDbContext))]
[Migration("20261223020000_Finance_Initial")]
public sealed class FinanceInitial : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema("finance");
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
                payout_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
            },
            constraints: table => table.PrimaryKey("pk_restaurant_statements", row => row.id));

        migrationBuilder.CreateTable(
            name: "statement_orders",
            schema: "finance",
            columns: table => new
            {
                order_id = table.Column<Guid>(type: "uuid", nullable: false),
                statement_id = table.Column<Guid>(type: "uuid", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_statement_orders", row => row.order_id);
                table.ForeignKey("fk_statement_orders_restaurant_statements_statement_id", row => row.statement_id,
                    "restaurant_statements", "id", principalSchema: "finance", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex("ix_restaurant_statements_restaurant_id_city_id_frozen_at",
            "restaurant_statements", new[] { "restaurant_id", "city_id", "frozen_at" }, schema: "finance");
        migrationBuilder.CreateIndex("ix_restaurant_statements_city_id_frozen_at",
            "restaurant_statements", new[] { "city_id", "frozen_at" }, schema: "finance");
        migrationBuilder.CreateIndex("ix_statement_orders_statement_id", "statement_orders", "statement_id", schema: "finance");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("statement_orders", "finance");
        migrationBuilder.DropTable("restaurant_statements", "finance");
    }

    protected override void BuildTargetModel(ModelBuilder modelBuilder) => FinanceDbContextModelSnapshot.BuildInitialModel(modelBuilder);
}
