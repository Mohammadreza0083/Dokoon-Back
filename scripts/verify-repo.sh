#!/usr/bin/env bash
# Repository hygiene checks. Exit code = number of failures.
set -u
cd "$(git rev-parse --show-toplevel)"
fail=0
check() { if eval "$2" >/dev/null 2>&1; then echo "ok   $1"; else echo "FAIL $1"; fail=$((fail+1)); fi; }

for f in .gitignore .dockerignore .gitattributes .editorconfig global.json Directory.Build.props \
         Directory.Packages.props .env.example .gitleaks.toml .githooks/pre-push \
         .github/pull_request_template.md scripts/setup-dev.sh; do
  check "exists: $f" "test -f '$f'"
done

check ".env is ignored"                 "git check-ignore -q .env"
check ".env.local is ignored"           "git check-ignore -q .env.local"
check ".env.example is NOT ignored"     "! git check-ignore -q .env.example"
check ".worktrees/ is ignored"          "git check-ignore -q .worktrees/x"
check "bin/ obj/ ignored"               "git check-ignore -q src/A/bin/x && git check-ignore -q src/A/obj/x"
check "fetched contracts ignored"       "git check-ignore -q contracts/customer.yaml"
check "contracts.lock NOT ignored"      "! git check-ignore -q contracts/contracts.lock"
check "private keys ignored"           "git check-ignore -q x.pem && git check-ignore -q x.key && git check-ignore -q x.pfx"

for p in .env '.env.*' .git '**/bin' '**/obj' tests .worktrees; do
  check ".dockerignore has $p"          "grep -qxF '$p' .dockerignore"
done

check "lf line endings"                 "grep -qE '^\* +text=auto +eol=lf' .gitattributes"
check "sh files lf"                     "grep -qE '^\*\.sh +text +eol=lf' .gitattributes"
check "file-scoped namespaces"          "grep -q 'csharp_style_namespace_declarations *= *file_scoped' .editorconfig"
check "global.json pins sdk 10"         "grep -qE '\"version\" *: *\"10\.0\.' global.json"
check "net10.0"                         "grep -q '<TargetFramework>net10.0</TargetFramework>' Directory.Build.props"
check "nullable"                        "grep -q '<Nullable>enable</Nullable>' Directory.Build.props"
check "warnings as errors"              "grep -q '<TreatWarningsAsErrors>true</TreatWarningsAsErrors>' Directory.Build.props"
check "analysis level"                  "grep -q '<AnalysisLevel>latest-recommended</AnalysisLevel>' Directory.Build.props"
check "central package management"      "grep -q '<ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>' Directory.Packages.props"
check "no Version= in any csproj"       "! grep -rl --include=*.csproj 'PackageReference[^>]*Version=' src tests templates 2>/dev/null | grep -q ."

# .env.example: every secret-looking key has an empty or CHANGE_ME value
check ".env.example has placeholders only" \
  "! grep -iE '^[A-Za-z0-9_]*(PASSWORD|SECRET|KEY|TOKEN|CONNECTIONSTRING)[A-Za-z0-9_]*=' .env.example | grep -vE '=(CHANGE_ME)?$' | grep -q ."
for k in Database__ConnectionString Database__MigrationConnectionString Redis__ConnectionString Storage__Endpoint \
         Storage__AccessKey Storage__SecretKey Storage__Bucket POSTGRES_PASSWORD DOKOON_OWNER_PASSWORD \
         DOKOON_APP_PASSWORD REDIS_PASSWORD GRAFANA_ADMIN_PASSWORD Serilog__LokiUrl \
         Identity__FixedOtpCode Identity__SmsProvider Identity__TokenHashKey; do
  check ".env.example declares $k"      "grep -q '^$k=' .env.example"
done

check "pre-push is executable"          "test -x .githooks/pre-push || git ls-files -s .githooks/pre-push | grep -q '^100755'"
check "pre-push runs gitleaks"          "grep -q 'gitleaks' .githooks/pre-push"
check "pre-push fails closed"           "grep -q 'set -euo pipefail' .githooks/pre-push"
check "setup-dev sets hooksPath"        "grep -q 'core.hooksPath .githooks' scripts/setup-dev.sh"
check "gitleaks config extends default" "grep -q 'useDefault *= *true' .gitleaks.toml"
check "PR template: Jira key"           "grep -q 'KAN-' .github/pull_request_template.md"
check "PR template: TDD"                "grep -qi 'red.*green\|TDD' .github/pull_request_template.md"
check "PR template: secrets"            "grep -qi 'gitleaks' .github/pull_request_template.md"

# Binary files (image fixtures) are skipped (-I): their bytes can fall in the range by chance.
check "no Persian/Arabic characters outside docs" \
  "! LC_ALL=C.UTF-8 git grep -qIP --untracked '[\x{0600}-\x{06FF}]' -- . ':!*.md'"

echo "failures: $fail"
exit $fail
