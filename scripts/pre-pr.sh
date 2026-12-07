#!/usr/bin/env bash
# Runs the same checks as CI (.github/workflows/ci.yml) before a pull request is opened or updated.
# Usage: bash scripts/pre-pr.sh [--image]   (--image also builds the api and migrations images)
set -uo pipefail
cd "$(git rev-parse --show-toplevel)"
fail=0
step() { echo; echo "==> $1"; shift; if "$@"; then echo "ok"; else echo "FAILED: $*"; fail=$((fail+1)); fi; }

step "hygiene"              bash scripts/verify-repo.sh
step "fetch contracts"      bash scripts/fetch-contracts.sh
step "restore"              dotnet restore Dokoon.slnx
step "format"               dotnet format Dokoon.slnx --verify-no-changes --no-restore
step "build (warnings are errors)" dotnet build Dokoon.slnx -c Release --no-restore -warnaserror
step "vulnerable packages"  bash scripts/check-vulnerable.sh

mapfile -t projects < <(bash scripts/test-projects.sh)
[ "${#projects[@]}" -gt 0 ] || { echo "no test projects found"; exit 1; }
for project in "${projects[@]}"; do
  step "test $(basename "$(dirname "$project")")" dotnet test --project "$(dirname "$project")" -c Release --no-build
done
step "test contracts"       dotnet test --project tests/Dokoon.ContractTests -c Release --no-build

if [ "${1:-}" = "--image" ]; then
  step "image: api"         docker build --target final -t dokoon-api-precheck .
  step "image: media self-test" docker run --rm dokoon-api-precheck --self-test-media
  step "image: migrations"  docker build --target migrations -t dokoon-migrations-precheck .
  docker rmi dokoon-api-precheck dokoon-migrations-precheck >/dev/null 2>&1 || true
fi

echo; echo "pre-pr failures: $fail"
exit "$fail"
