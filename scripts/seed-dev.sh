#!/usr/bin/env bash
# Run after the Geo migrations against the local Development Compose stack.
set -euo pipefail
cd "$(dirname "$0")/.."

if [[ "${DOTNET_ENVIRONMENT:-Development}" != Development ||
      "${ASPNETCORE_ENVIRONMENT:-Development}" != Development ]]; then
    echo "Geo seed requires Development." >&2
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

# The compact JSON is one COPY input row. A temporary table keeps both inserts atomic.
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
COMMIT;
SQL
} | docker exec -i "$db_id" psql -X -v ON_ERROR_STOP=1 -U postgres -d dokoon
