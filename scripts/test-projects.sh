#!/usr/bin/env bash
# Prints every test project at any depth (the IsTestProject marker), one per line, except the
# contract tests: those need the fetched contract files and run in their own CI job.
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
grep -rl --include='*.csproj' '<IsTestProject>true</IsTestProject>' tests | grep -v 'ContractTests' | sort
