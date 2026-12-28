using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Onboarding.Infrastructure.Persistence.Migrations
{
    public partial class Onboarding_FieldEncryption : Migration
    {
        private static readonly (string Table, string Column, int Length, bool Nullable)[] Fields =
        [
            ("couriers", "national_id", 10, true),
            ("couriers", "sheba", 34, true),
            ("fleets", "sheba", 34, true),
            ("restaurant_applications", "sheba", 34, false),
            ("sheba_change_requests", "new_sheba", 34, false),
            ("sheba_change_requests", "previous_sheba", 34, true),
        ];

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var field in Fields)
            {
                migrationBuilder.AlterColumn<string>(
                    name: field.Column,
                    schema: "onboarding",
                    table: field.Table,
                    type: "character varying(128)",
                    maxLength: 128,
                    nullable: field.Nullable,
                    oldClrType: typeof(string),
                    oldType: $"character varying({field.Length})",
                    oldMaxLength: field.Length,
                    oldNullable: field.Nullable);
            }
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Never shrink ciphertext-bearing columns, including after a partial backfill.
            foreach (var field in Fields)
            {
                migrationBuilder.Sql($"""
                    DO $$ BEGIN
                        IF EXISTS (SELECT 1 FROM onboarding.{field.Table} WHERE {field.Column} LIKE 'v1.%') THEN
                            RAISE EXCEPTION 'Cannot reverse field encryption migration while ciphertext exists.';
                        END IF;
                    END $$;
                    """);
                migrationBuilder.AlterColumn<string>(
                    name: field.Column,
                    schema: "onboarding",
                    table: field.Table,
                    type: $"character varying({field.Length})",
                    maxLength: field.Length,
                    nullable: field.Nullable,
                    oldClrType: typeof(string),
                    oldType: "character varying(128)",
                    oldMaxLength: 128,
                    oldNullable: field.Nullable);
            }
        }
    }
}
