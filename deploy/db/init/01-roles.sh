#!/usr/bin/env bash
# Runs once, when the postgis container initialises an empty data directory.
set -euo pipefail
: "${DOKOON_OWNER_PASSWORD:?DOKOON_OWNER_PASSWORD is required}"
: "${DOKOON_APP_PASSWORD:?DOKOON_APP_PASSWORD is required}"

psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" \
  -v owner_password="$DOKOON_OWNER_PASSWORD" \
  -v app_password="$DOKOON_APP_PASSWORD" \
  -v dbname="$POSTGRES_DB" \
  -f /docker-entrypoint-initdb.d/sql/roles.sql
