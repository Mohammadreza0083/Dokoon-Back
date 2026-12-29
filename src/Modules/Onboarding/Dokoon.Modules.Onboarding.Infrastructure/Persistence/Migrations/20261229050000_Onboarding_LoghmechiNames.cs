using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Onboarding.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Onboarding_LoghmechiNames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE onboarding.restaurant_applications SET delivery_provider = 'LOGHMECHI' WHERE delivery_provider = 'DOKOON'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE onboarding.restaurant_applications SET delivery_provider = 'DOKOON' WHERE delivery_provider = 'LOGHMECHI'");
        }
    }
}
