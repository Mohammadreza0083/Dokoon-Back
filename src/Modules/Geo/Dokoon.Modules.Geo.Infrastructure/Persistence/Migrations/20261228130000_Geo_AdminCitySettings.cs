using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Geo.Infrastructure.Persistence.Migrations;

public partial class Geo_AdminCitySettings : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<double>("delivery_radius_km", "cities", "double precision", schema: "geo", nullable: true);
        migrationBuilder.AddColumn<string>("operating_hours", "cities", "jsonb", schema: "geo", nullable: true);
        migrationBuilder.AddColumn<string>("support_phone", "cities", "character varying(11)", schema: "geo", maxLength: 11, nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("delivery_radius_km", "cities", "geo");
        migrationBuilder.DropColumn("operating_hours", "cities", "geo");
        migrationBuilder.DropColumn("support_phone", "cities", "geo");
    }
}
