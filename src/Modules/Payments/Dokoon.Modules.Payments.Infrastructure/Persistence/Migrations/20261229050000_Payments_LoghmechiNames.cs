using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Payments.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Payments_LoghmechiNames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE payments.admin_payment_actions SET payer = 'LOGHMECHI' WHERE payer = 'DOKOON'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE payments.admin_payment_actions SET payer = 'DOKOON' WHERE payer = 'LOGHMECHI'");
        }
    }
}
