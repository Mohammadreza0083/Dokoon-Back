#!/usr/bin/env bash
# Runs on the server's runner. Needs SHA (commit to deploy) and ENV_FILE (secrets kept on the server).
set -euo pipefail
: "${SHA:?}" "${ENV_FILE:?}" "${GITHUB_REPOSITORY:?}"
cd "$(git rev-parse --show-toplevel)"
[ -r "$ENV_FILE" ] || { echo "deploy: cannot read $ENV_FILE" >&2; exit 1; }

base="ghcr.io/${GITHUB_REPOSITORY,,}"
export API_IMAGE="$base/api:$SHA"
compose=(docker compose --env-file "$ENV_FILE" -f deploy/docker-compose.yml -f deploy/docker-compose.deploy.yml)

docker pull "$API_IMAGE"
docker pull "$base/migrations:$SHA"

"${compose[@]}" up -d --wait postgis
# Migrations run once, before the new API starts, with the owner connection only.
value="$(sed -n 's/^Database__MigrationConnectionString=//p' "$ENV_FILE" | tr -d '\r')"
[ -n "$value" ] || { echo "deploy: Database__MigrationConnectionString is missing" >&2; exit 1; }
Database__MigrationConnectionString="$value" docker run --rm --network dokoon_default \
  -e Database__MigrationConnectionString "$base/migrations:$SHA"

"${compose[@]}" up -d --wait --wait-timeout 300
