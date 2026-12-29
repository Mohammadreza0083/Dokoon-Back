using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Finance.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Finance_DebtPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "debt_payments",
                schema: "finance",
                table: "restaurant_statements",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.CreateTable(
                name: "debt_payments",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    payment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    restaurant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    city_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<long>(type: "bigint", nullable: false),
                    paid_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    statement_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_debt_payments", x => x.id);
                    table.CheckConstraint("ck_debt_payments_amount", "amount > 0");
                    table.ForeignKey(
                        name: "fk_debt_payments_restaurant_statements_statement_id",
                        column: x => x.statement_id,
                        principalSchema: "finance",
                        principalTable: "restaurant_statements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_debt_payments_payment_id_city_id",
                schema: "finance",
                table: "debt_payments",
                columns: new[] { "payment_id", "city_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_debt_payments_restaurant_id",
                schema: "finance",
                table: "debt_payments",
                column: "restaurant_id");

            migrationBuilder.CreateIndex(
                name: "ix_debt_payments_statement_id",
                schema: "finance",
                table: "debt_payments",
                column: "statement_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "debt_payments", schema: "finance");
            migrationBuilder.DropColumn(name: "debt_payments", schema: "finance", table: "restaurant_statements");
        }
    }
}
