using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Payments.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Payments_RestaurantDebt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "order_id",
                schema: "payments",
                table: "payments",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<string>(
                name: "purpose",
                schema: "payments",
                table: "payments",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "order");

            migrationBuilder.AddColumn<Guid>(
                name: "restaurant_id",
                schema: "payments",
                table: "payments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "return_app",
                schema: "payments",
                table: "payments",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_payments_restaurant_id_created_at",
                schema: "payments",
                table: "payments",
                columns: new[] { "restaurant_id", "created_at" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_payment_purpose",
                schema: "payments",
                table: "payments",
                sql: "(purpose = 'order' AND order_id IS NOT NULL AND restaurant_id IS NULL AND return_app IS NULL) OR (purpose = 'restaurant_debt' AND order_id IS NULL AND restaurant_id IS NOT NULL AND return_app IN ('restaurant-web', 'restaurant-android') AND return_app IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Downgrade is safe only while no debt payment exists; never erase financial history.
            migrationBuilder.Sql("DO $$ BEGIN IF EXISTS (SELECT 1 FROM payments.payments WHERE purpose = 'restaurant_debt') THEN RAISE EXCEPTION 'Cannot downgrade while debt payments exist.'; END IF; END; $$;");

            migrationBuilder.DropCheckConstraint("ck_payment_purpose", "payments", "payments");
            migrationBuilder.DropIndex("ix_payments_restaurant_id_created_at", "payments", "payments");
            migrationBuilder.DropColumn("purpose", "payments", "payments");
            migrationBuilder.DropColumn("restaurant_id", "payments", "payments");
            migrationBuilder.DropColumn("return_app", "payments", "payments");

            migrationBuilder.AlterColumn<Guid>(
                name: "order_id",
                schema: "payments",
                table: "payments",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
