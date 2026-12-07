using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Catalog.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class Catalog_Discovery : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Catalog_Initial created the tables. This migration adds the read functions and records their EF model.
        migrationBuilder.Sql("""
            CREATE FUNCTION catalog.distance_km(lat double precision, lng double precision, origin_lat double precision, origin_lng double precision)
            RETURNS double precision
            LANGUAGE sql IMMUTABLE STRICT PARALLEL SAFE AS $$
                SELECT ST_DistanceSphere(
                    ST_SetSRID(ST_MakePoint(lng, lat), 4326),
                    ST_SetSRID(ST_MakePoint(origin_lng, origin_lat), 4326)
                ) / 1000.0
            $$;

            CREATE FUNCTION catalog.scheduled_open(schedule jsonb, weekday integer, local_clock time without time zone)
            RETURNS boolean
            LANGUAGE sql IMMUTABLE STRICT PARALLEL SAFE AS $$
                SELECT EXISTS (
                    SELECT 1
                    FROM jsonb_to_recordset(schedule) AS hours("Day" integer, "Open" boolean, "From" time, "To" time)
                    WHERE hours."Open" AND (
                        (hours."Day" = weekday AND local_clock >= hours."From"
                            AND (hours."To" < hours."From" OR local_clock < hours."To"))
                        OR (hours."Day" = (weekday + 6) % 7 AND hours."To" < hours."From"
                            AND local_clock < hours."To")
                    )
                )
            $$;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP FUNCTION catalog.scheduled_open(jsonb, integer, time without time zone);
            DROP FUNCTION catalog.distance_km(double precision, double precision, double precision, double precision);
            """);
    }
}
