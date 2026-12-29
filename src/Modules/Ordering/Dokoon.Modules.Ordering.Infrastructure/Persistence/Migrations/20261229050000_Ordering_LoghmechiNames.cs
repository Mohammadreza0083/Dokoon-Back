using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Ordering.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Ordering_LoghmechiNames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE ordering.orders SET courier_mode = 'loghmechi' WHERE courier_mode = 'dokoon'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE ordering.orders SET courier_mode = 'dokoon' WHERE courier_mode = 'loghmechi'");
        }
    }
}
