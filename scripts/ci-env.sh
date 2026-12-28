#!/usr/bin/env bash
# Writes a throw-away .env with random secrets for CI. Refuses to overwrite an existing file.
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
[ ! -e .env ] || { echo "ci-env: .env already exists, refusing to overwrite" >&2; exit 1; }
[ ! -e .env.field-encryption ] || { echo "ci-env: .env.field-encryption already exists, refusing to overwrite" >&2; exit 1; }

rand() { openssl rand -hex 16; }
postgres="$(rand)" owner="$(rand)" app="$(rand)" redis="$(rand)" s3_access="$(rand)" s3_secret="$(rand)" grafana="$(rand)" token_key="$(openssl rand -base64 32)"
push_token_key="$(openssl rand -base64 32)" field_key="$(openssl rand -base64 32)"
db="Host=postgis;Port=5432;Database=dokoon"

umask 077
awk -v FS='=' -v OFS='=' \
  -v pg="$postgres" -v ow="$owner" -v ap="$app" -v rd="$redis" -v sa="$s3_access" -v ss="$s3_secret" \
  -v gf="$grafana" -v tk="$token_key" -v tk_push="$push_token_key" -v fk="$field_key" -v db="$db" '
  BEGIN {
    v["POSTGRES_PASSWORD"] = pg; v["DOKOON_OWNER_PASSWORD"] = ow; v["DOKOON_APP_PASSWORD"] = ap
    v["REDIS_PASSWORD"] = rd; v["Storage__AccessKey"] = sa; v["Storage__SecretKey"] = ss
    v["GRAFANA_ADMIN_PASSWORD"] = gf; v["Identity__TokenHashKey"] = tk
    v["Customers__PushTokenHashKey"] = tk_push
    # The key id is part of the variable name, so the placeholder name is replaced as well.
    v["Onboarding__FieldEncryption__ActiveKeyId"] = "ci"
    v["Onboarding__FieldEncryption__Keys__CHANGE_ME"] = fk
    name["Onboarding__FieldEncryption__Keys__CHANGE_ME"] = "Onboarding__FieldEncryption__Keys__ci"
    # CI uses Fake SMS, disabled maps and no bootstrap administrator.
    v["Identity__Kavenegar__ApiKey"] = ""; v["Identity__SmsIr__ApiKey"] = ""
    v["Maps__Neshan__ApiKey"] = ""; v["Maps__Balad__ApiKey"] = ""
    v["Admin__BootstrapPhone"] = ""; v["Admin__BootstrapPassword"] = ""
    # No payment gateway merchants in CI; the gateways report themselves unconfigured.
    v["Payments__Gateways__Zibal__Merchant"] = ""; v["Payments__Gateways__Zarinpal__MerchantId"] = ""
    # Push providers are disabled in CI; leave their credentials empty.
    v["Notifications__Fcm__ServiceAccountJson"] = ""
    v["Notifications__WebPush__PrivateKey"] = ""; v["Notifications__WebPush__PublicKey"] = ""
    v["Storage__PublicEndpoint"] = "https://media.ci.invalid"
    v["Database__ConnectionString"] = db ";Username=dokoon_app;Password=" ap
    v["Database__MigrationConnectionString"] = db ";Username=dokoon_owner;Password=" ow
    v["Redis__ConnectionString"] = "redis:6379,password=" rd ",abortConnect=false"
  }
  /^[A-Za-z]/ && ($1 in v) { print (($1 in name) ? name[$1] : $1), v[$1]; next }
  { print }
' .env.example > .env

! grep -Eq '^[^#]*=CHANGE_ME$' .env || { echo "ci-env: some placeholders were not filled" >&2; exit 1; }
# Compose reads the field encryption keys from their own file.
grep '^Onboarding__FieldEncryption__' .env > .env.field-encryption
