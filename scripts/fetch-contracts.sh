#!/usr/bin/env bash
# Writes contracts/{customer,restaurant,courier,admin}.yaml from contracts/contracts.lock.
# Uses a sibling ../frontend checkout when it has that commit, otherwise the GitHub API (GH_TOKEN).
set -euo pipefail
root="$(git rev-parse --show-toplevel)"
cd "$root"
lock=contracts/contracts.lock

value() {
  local v
  v="$(sed -n "s/^$1=//p" "$lock" | tr -d '\r')"
  [ -n "$v" ] || { echo "fetch-contracts: '$1' is missing from $lock" >&2; exit 1; }
  printf '%s' "$v"
}

repo="$(value repo)"
ref="$(value ref)"
[[ "$ref" =~ ^[0-9a-f]{40}$ ]] || { echo "fetch-contracts: ref must be a full commit id" >&2; exit 1; }
admin_ref="$(value admin_ref)"
[[ "$admin_ref" =~ ^[0-9a-f]{40}$ ]] || { echo "fetch-contracts: admin_ref must be a full commit id" >&2; exit 1; }

# The main checkout, also when this runs inside a linked worktree.
main_checkout="$(cd "$(git rev-parse --git-common-dir)/.." && pwd)"
frontend="$main_checkout/../frontend"

for name in customer restaurant courier admin; do
  contract_ref="$ref"
  if [[ "$name" == admin ]]; then
    contract_ref="$admin_ref"
  fi
  path="$(value "$name")"
  target="contracts/$name.yaml"
  if git -C "$frontend" cat-file -e "$contract_ref:$path" 2>/dev/null; then
    git -C "$frontend" show "$contract_ref:$path" >"$target.tmp"
  elif command -v gh >/dev/null 2>&1; then
    gh api -H 'Accept: application/vnd.github.raw+json' "repos/$repo/contents/$path?ref=$contract_ref" >"$target.tmp"
  else
    echo "fetch-contracts: no frontend checkout with $contract_ref and no gh CLI" >&2
    exit 1
  fi
  [ -s "$target.tmp" ] || { echo "fetch-contracts: $name is empty" >&2; exit 1; }
  # Owner decision 2026-12-29: the brand is Loghme Chi. The pinned frontend commits still carry the old wire
  # names, so they are translated here; the expressions change nothing in a contract that is already renamed.
  sed -i -E -f scripts/contract-names.sed "$target.tmp"
  mv "$target.tmp" "$target"
  echo "fetched $target"
done
