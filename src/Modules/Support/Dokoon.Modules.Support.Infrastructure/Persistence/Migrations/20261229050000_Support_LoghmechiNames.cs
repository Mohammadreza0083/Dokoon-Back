using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Support.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Support_LoghmechiNames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE support.revisions SET payload = replace(payload::text, '\"DOKOON\"', '\"LOGHMECHI\"') WHERE payload::text LIKE '%\"DOKOON\"%'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE support.revisions SET payload = replace(payload::text, '\"LOGHMECHI\"', '\"DOKOON\"') WHERE payload::text LIKE '%\"LOGHMECHI\"%'");
        }
    }
}
