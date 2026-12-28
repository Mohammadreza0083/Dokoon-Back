using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Dokoon.Modules.Onboarding.Infrastructure.Persistence.Migrations;

[DbContext(typeof(OnboardingDbContext))]
[Migration("20261223220000_Onboarding_RestaurantTerms")]
public sealed class OnboardingRestaurantTerms : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
        => migrationBuilder.CreateTable(
            name: "restaurant_terms_acceptances",
            schema: "onboarding",
            columns: table => new
            {
                manager_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                terms_version = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                accepted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                registration_accepted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
            },
            constraints: table => table.PrimaryKey("pk_restaurant_terms_acceptances", x => new { x.manager_user_id, x.terms_version }));

    protected override void Down(MigrationBuilder migrationBuilder)
        => migrationBuilder.DropTable(name: "restaurant_terms_acceptances", schema: "onboarding");
}
