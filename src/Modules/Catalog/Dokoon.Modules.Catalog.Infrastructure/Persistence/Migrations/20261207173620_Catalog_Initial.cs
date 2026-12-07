using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dokoon.Modules.Catalog.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Catalog_Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "catalog");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:postgis", ",,");

            migrationBuilder.CreateTable(
                name: "inbox_messages",
                schema: "catalog",
                columns: table => new
                {
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    consumer = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inbox_messages", x => new { x.message_id, x.consumer });
                });

            migrationBuilder.CreateTable(
                name: "outbox_messages",
                schema: "catalog",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox_messages", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_occurred_at",
                schema: "catalog",
                table: "outbox_messages",
                column: "occurred_at",
                filter: "processed_at IS NULL");

            migrationBuilder.Sql("""
                CREATE EXTENSION IF NOT EXISTS pg_trgm;

                CREATE TABLE catalog.restaurants (
                    id uuid CONSTRAINT pk_restaurants PRIMARY KEY,
                    manager_user_id uuid NOT NULL,
                    city_id uuid NOT NULL,
                    name varchar(80) NOT NULL,
                    search_text varchar(161) NOT NULL,
                    sub varchar(80),
                    address_text varchar(300) NOT NULL,
                    lat double precision NOT NULL,
                    lng double precision NOT NULL,
                    phone varchar(32),
                    status varchar(16) NOT NULL,
                    is_open_switch boolean NOT NULL,
                    allow_cash boolean NOT NULL,
                    allow_extras boolean NOT NULL,
                    eta_min integer NOT NULL,
                    eta_max integer NOT NULL,
                    delivery_fee bigint NOT NULL,
                    min_order bigint NOT NULL,
                    commission_percent numeric(5, 2) NOT NULL,
                    rating double precision NOT NULL,
                    review_count integer NOT NULL,
                    cover_upload_id uuid,
                    cover_url text,
                    tags text[] NOT NULL,
                    weekly_hours jsonb NOT NULL,
                    created_at timestamptz NOT NULL,
                    deleted_at timestamptz
                );

                CREATE UNIQUE INDEX ix_restaurants_manager_user_id ON catalog.restaurants (manager_user_id) WHERE deleted_at IS NULL;
                CREATE INDEX ix_restaurants_city_rating ON catalog.restaurants (city_id, rating DESC, id);
                CREATE INDEX ix_restaurants_search_text ON catalog.restaurants USING gin (search_text gin_trgm_ops);

                CREATE TABLE catalog.cuisines (
                    id uuid CONSTRAINT pk_cuisines PRIMARY KEY,
                    slug varchar(64) NOT NULL,
                    title varchar(80) NOT NULL,
                    image_url text,
                    sort integer NOT NULL,
                    is_active boolean NOT NULL
                );
                CREATE UNIQUE INDEX ix_cuisines_slug ON catalog.cuisines (slug);

                CREATE TABLE catalog.restaurant_cuisines (
                    restaurant_id uuid NOT NULL CONSTRAINT fk_restaurant_cuisines_restaurants_restaurant_id REFERENCES catalog.restaurants (id) ON DELETE CASCADE,
                    cuisine_id uuid NOT NULL CONSTRAINT fk_restaurant_cuisines_cuisines_cuisine_id REFERENCES catalog.cuisines (id),
                    CONSTRAINT pk_restaurant_cuisines PRIMARY KEY (restaurant_id, cuisine_id)
                );
                CREATE INDEX ix_restaurant_cuisines_cuisine_id ON catalog.restaurant_cuisines (cuisine_id, restaurant_id);

                CREATE TABLE catalog.menu_categories (
                    id uuid CONSTRAINT pk_menu_categories PRIMARY KEY,
                    restaurant_id uuid NOT NULL CONSTRAINT fk_menu_categories_restaurants_restaurant_id REFERENCES catalog.restaurants (id) ON DELETE CASCADE,
                    label varchar(40) NOT NULL,
                    sort integer NOT NULL,
                    created_at timestamptz NOT NULL
                );
                CREATE INDEX ix_menu_categories_restaurant_sort ON catalog.menu_categories (restaurant_id, sort, id);

                CREATE TABLE catalog.foods (
                    id uuid CONSTRAINT pk_foods PRIMARY KEY,
                    restaurant_id uuid NOT NULL CONSTRAINT fk_foods_restaurants_restaurant_id REFERENCES catalog.restaurants (id) ON DELETE CASCADE,
                    category_id uuid NOT NULL,
                    name varchar(80) NOT NULL,
                    search_text varchar(80) NOT NULL,
                    description varchar(300),
                    price bigint NOT NULL,
                    art text,
                    available boolean NOT NULL,
                    option_groups jsonb NOT NULL,
                    discount_price bigint,
                    discount_label varchar(16),
                    discount_ends_at timestamptz,
                    photo_status varchar(16) NOT NULL,
                    pending_photo_upload_id uuid,
                    photo_reject_reason varchar(200),
                    photo_url text,
                    created_at timestamptz NOT NULL,
                    updated_at timestamptz NOT NULL,
                    deleted_at timestamptz
                );

                CREATE INDEX ix_foods_restaurant_category ON catalog.foods (restaurant_id, category_id, id);
                CREATE INDEX ix_foods_search_text ON catalog.foods USING gin (search_text gin_trgm_ops);

                CREATE TABLE catalog.search_queries (
                    id uuid CONSTRAINT pk_search_queries PRIMARY KEY,
                    user_id uuid,
                    text varchar(60) NOT NULL,
                    created_at timestamptz NOT NULL
                );
                CREATE INDEX ix_search_queries_user_recent ON catalog.search_queries (user_id, created_at DESC);
                CREATE INDEX ix_search_queries_created_at ON catalog.search_queries (created_at DESC);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TABLE catalog.search_queries;
                DROP TABLE catalog.foods;
                DROP TABLE catalog.menu_categories;
                DROP TABLE catalog.restaurant_cuisines;
                DROP TABLE catalog.cuisines;
                DROP TABLE catalog.restaurants;
                """);

            migrationBuilder.DropTable(
                name: "inbox_messages",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "outbox_messages",
                schema: "catalog");
        }
    }
}
