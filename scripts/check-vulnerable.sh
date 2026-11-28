#!/usr/bin/env bash
# Fails on any known-vulnerable NuGet package, direct or transitive. Fails closed if the check cannot run.
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
dotnet restore Dokoon.slnx >/dev/null
report="$(dotnet list Dokoon.slnx package --vulnerable --include-transitive 2>&1)" || { echo "$report"; exit 1; }
echo "$report"
if grep -q 'has the following vulnerable packages' <<<"$report"; then
  echo "check-vulnerable: vulnerable packages found" >&2
  exit 1
fi
