#!/usr/bin/env bash
# One-time developer setup.
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
git config core.hooksPath .githooks
chmod +x .githooks/* scripts/*.sh
echo "hooks enabled (.githooks)"
