#!/usr/bin/env bash
# Run after the migrations against the local Development Compose stack.
set -euo pipefail
cd "$(dirname "$0")/.."

if [[ "${DOTNET_ENVIRONMENT:-Development}" != Development ||
      "${ASPNETCORE_ENVIRONMENT:-Development}" != Development ]]; then
    echo "Development seed requires Development." >&2
    exit 1
fi

compose=(docker compose --env-file .env -f deploy/docker-compose.yml)
api_id="$("${compose[@]}" ps -q api)"
db_id="$("${compose[@]}" ps -q postgis)"
if [[ -z "$api_id" || -z "$db_id" ]]; then
    echo "Start the local API and PostGIS before seeding." >&2
    exit 1
fi

api_env="$(docker inspect --format '{{range .Config.Env}}{{println .}}{{end}}' "$api_id")"
if ! grep -Fxq 'ASPNETCORE_ENVIRONMENT=Development' <<< "$api_env" ||
    grep -Eq '^DOTNET_ENVIRONMENT=(.+)$' <<< "$(grep -v '^DOTNET_ENVIRONMENT=Development$' <<< "$api_env")"; then
    echo "The running API must use the Development environment." >&2
    exit 1
fi

# Each JSON file is one COPY input row. The seed loads in a single transaction.
{
    cat <<'SQL'
BEGIN;
CREATE TEMP TABLE geo_seed (content jsonb) ON COMMIT DROP;
COPY geo_seed FROM STDIN;
SQL
    tr -d '\r\n' < deploy/db/seed/geo-dev.geojson
    printf '\n\\.\n'
    cat <<'SQL'
WITH features AS (
    SELECT jsonb_array_elements(content->'features') AS feature FROM geo_seed
)
INSERT INTO geo.cities (id, name, center, sort_order, is_active)
SELECT (feature->'properties'->>'cityId')::uuid,
       feature->'properties'->>'city',
       ST_SetSRID(ST_MakePoint(
           (feature->'properties'->'center'->>0)::double precision,
           (feature->'properties'->'center'->>1)::double precision), 4326),
       0, true
FROM features
ON CONFLICT (id) DO NOTHING;

WITH features AS (
    SELECT jsonb_array_elements(content->'features') AS feature FROM geo_seed
)
INSERT INTO geo.service_zones (id, city_id, name, area, is_active)
SELECT (feature->'properties'->>'zoneId')::uuid,
       (feature->'properties'->>'cityId')::uuid,
       feature->'properties'->>'zone',
       ST_Multi(ST_SetSRID(ST_GeomFromGeoJSON(feature->'geometry'), 4326)),
       true
FROM features
ON CONFLICT (id) DO NOTHING;
SQL
    cat <<'SQL'
CREATE TEMP TABLE catalog_seed (content jsonb) ON COMMIT DROP;
COPY catalog_seed FROM STDIN;
SQL
    tr -d '\r\n' < deploy/db/seed/catalog-dev.json
    printf '\n\\.\n'
    cat <<'SQL'
CREATE TEMP VIEW seed_restaurants AS
SELECT r.* FROM catalog_seed s CROSS JOIN LATERAL jsonb_array_elements(s.content->'restaurants') AS r(data);

INSERT INTO identity.users (id, phone, status, created_at)
SELECT (data->>'managerId')::uuid, data->>'managerPhone', 'Active', CURRENT_TIMESTAMP
FROM seed_restaurants
ON CONFLICT DO NOTHING;

INSERT INTO catalog.cuisines (id, slug, title, sort, is_active)
SELECT (c->>'id')::uuid, c->>'slug', c->>'title', (c->>'sort')::int, true
FROM catalog_seed s CROSS JOIN LATERAL jsonb_array_elements(s.content->'cuisines') AS c
ON CONFLICT (id) DO NOTHING;

INSERT INTO catalog.restaurants (
    id, manager_user_id, city_id, name, search_text, address_text, lat, lng, status,
    is_open_switch, allow_cash, allow_extras, eta_min, eta_max, delivery_fee, min_order,
    commission_percent, rating, review_count, tags, weekly_hours, created_at
)
SELECT (data->>'id')::uuid, u.id, (data->>'cityId')::uuid, data->>'name', lower(data->>'name'),
       data->>'address', (data->'location'->>'lat')::double precision, (data->'location'->>'lng')::double precision,
       'Active', true, true, true, 30, 45, (data->>'deliveryFee')::bigint, 0,
       12, 0, 0, ARRAY[]::text[],
       (SELECT jsonb_agg(jsonb_build_object('Day', day, 'Open', true, 'From', '10:00:00', 'To', '23:30:00'))
        FROM generate_series(0, 6) AS day),
       CURRENT_TIMESTAMP
FROM seed_restaurants s JOIN identity.users u ON u.phone = s.data->>'managerPhone' AND u.status = 'Active'
ON CONFLICT DO NOTHING;

INSERT INTO catalog.restaurant_cuisines (restaurant_id, cuisine_id)
SELECT r.id, (s.data->>'cuisineId')::uuid
FROM seed_restaurants s JOIN catalog.restaurants r ON r.id = (s.data->>'id')::uuid
ON CONFLICT DO NOTHING;

INSERT INTO catalog.menu_categories (id, restaurant_id, label, sort, created_at)
SELECT (c.data->>'id')::uuid, r.id, c.data->>'label', c.ordinal::int, CURRENT_TIMESTAMP
FROM seed_restaurants s JOIN catalog.restaurants r ON r.id = (s.data->>'id')::uuid
CROSS JOIN LATERAL jsonb_array_elements(s.data->'categories') WITH ORDINALITY AS c(data, ordinal)
ON CONFLICT (id) DO NOTHING;

INSERT INTO catalog.foods (
    id, restaurant_id, category_id, name, search_text, price, available, option_groups,
    photo_status, created_at, updated_at
)
SELECT (f->>'id')::uuid, m.restaurant_id, m.id, f->>'name', lower(f->>'name'), (f->>'price')::bigint,
       true, '[]'::jsonb, 'None', CURRENT_TIMESTAMP, CURRENT_TIMESTAMP
FROM seed_restaurants s CROSS JOIN LATERAL jsonb_array_elements(s.data->'categories') AS c
JOIN catalog.menu_categories m ON m.id = (c->>'id')::uuid
CROSS JOIN LATERAL jsonb_array_elements(c->'foods') AS f
ON CONFLICT (id) DO NOTHING;

DROP VIEW seed_restaurants;
COMMIT;
SQL
} | docker exec -i "$db_id" psql -X -v ON_ERROR_STOP=1 -U postgres -d dokoon
