#!/usr/bin/env bash
# Proves the pre-push hook blocks a secret, including from a linked worktree,
# and lets a clean commit through.
set -u
root="$(git rev-parse --show-toplevel)"
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
zero=0000000000000000000000000000000000000000
fail=0

git init -q "$tmp/main"
cd "$tmp/main" || exit 1
git config user.email t@example.test; git config user.name t; git config core.autocrlf false
cp "$root/.gitleaks.toml" . ; mkdir .githooks; cp "$root/.githooks/pre-push" .githooks/
git add -A; git commit -qm init
git worktree add -q "$tmp/wt" -b wt

run_hook() { echo "refs/heads/x $(git rev-parse HEAD) refs/heads/x $zero" | bash .githooks/pre-push >"$tmp/out.log" 2>&1; }

for dir in "$tmp/main" "$tmp/wt"; do
  cd "$dir" || exit 1
  if run_hook; then echo "ok   clean push allowed ($(basename "$dir"))"; else echo "FAIL clean push blocked ($(basename "$dir"))"; cat "$tmp/out.log"; fail=1; fi
  # Synthetic token assembled at run time so this repository never contains one.
  token="ghp_$(LC_ALL=C tr -dc 'A-Za-z0-9' </dev/urandom | head -c 36)"
  printf 'github_token = "%s"\n' "$token" > leak.txt
  git add leak.txt; git commit -qm leak
  if run_hook; then echo "FAIL secret was pushed ($(basename "$dir"))"; fail=1; else echo "ok   secret blocked ($(basename "$dir"))"; fi
  git reset -q --hard HEAD~1
done
exit $fail
