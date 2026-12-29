#!/usr/bin/env bash
# Run after the migrations against the local Development Compose stack.
set -euo pipefail
cd "$(dirname "$0")/.."

if [[ "${DOTNET_ENVIRONMENT:-Development}" != Development ||
      "${ASPNETCORE_ENVIRONMENT:-Development}" != Development ]]; then
    echo "Development seed requires Development." >&2
    exit 1
fi

compose=(docker compose --env-file .env -f deploy/docker-compose.yml)
api_id="$("${compose[@]}" ps -q api)"
db_id="$("${compose[@]}" ps -q postgis)"
if [[ -z "$api_id" || -z "$db_id" ]]; then
    echo "Start the local API and PostGIS before seeding." >&2
    exit 1
fi

api_env="$(docker inspect --format '{{range .Config.Env}}{{println .}}{{end}}' "$api_id")"
if ! grep -Fxq 'ASPNETCORE_ENVIRONMENT=Development' <<< "$api_env" ||
    grep -Eq '^DOTNET_ENVIRONMENT=(.+)$' <<< "$(grep -v '^DOTNET_ENVIRONMENT=Development$' <<< "$api_env")"; then
    echo "The running API must use the Development environment." >&2
    exit 1
fi

# Each JSON file is one COPY input row. The seed loads in a single transaction.
{
    cat <<'SQL'
BEGIN;
CREATE TEMP TABLE geo_seed (content jsonb) ON COMMIT DROP;
COPY geo_seed FROM STDIN;
SQL
    # Names carry \u escapes; COPY needs every backslash doubled.
    tr -d '\r\n' < deploy/db/seed/geo-dev.geojson | sed 's/\\/\\\\/g'
    printf '\n\\.\n'
    cat <<'SQL'
WITH features AS (
    SELECT jsonb_array_elements(content->'features') AS feature FROM geo_seed
)
INSERT INTO geo.cities (id, name, center, sort_order, is_active, delivery_radius_km)
SELECT (feature->'properties'->>'cityId')::uuid,
       feature->'properties'->>'city',
       ST_SetSRID(ST_MakePoint(
           (feature->'properties'->'center'->>0)::double precision,
           (feature->'properties'->'center'->>1)::double precision), 4326),
       (feature->'properties'->>'sortOrder')::int,
       (feature->'properties'->>'active')::boolean,
       (feature->'properties'->>'radiusKm')::double precision
FROM features
ON CONFLICT (id) DO NOTHING;

WITH features AS (
    SELECT jsonb_array_elements(content->'features') AS feature FROM geo_seed
)
INSERT INTO geo.service_zones (id, city_id, name, area, is_active)
SELECT (feature->'properties'->>'zoneId')::uuid,
       (feature->'properties'->>'cityId')::uuid,
       feature->'properties'->>'zone',
       ST_Multi(ST_SetSRID(ST_GeomFromGeoJSON(feature->'geometry'), 4326)),
       true
FROM features
ON CONFLICT (id) DO NOTHING;

-- Databases seeded before the owner's cities still have a test city in Tehran. The same row becomes Nain and its
-- test places move with it, so partners, addresses and orders stay consistent. Runs once: the old name is gone after.
CREATE TEMP TABLE old_test_city ON COMMIT DROP AS
SELECT id, 32.8611 - 35.7 AS north, 53.0860 - 51.4 AS east FROM geo.cities
WHERE id = '019b0000-0000-7000-8000-000000000001' AND name = 'Tehran (development)';

UPDATE catalog.restaurants r SET lat = r.lat + c.north, lng = r.lng + c.east,
       address_text = replace(r.address_text, ', Tehran', ', Nain')
FROM old_test_city c WHERE r.city_id = c.id AND r.lat BETWEEN 35.66 AND 35.76 AND r.lng BETWEEN 51.36 AND 51.46;

UPDATE onboarding.restaurant_applications a SET lat = a.lat + c.north, lng = a.lng + c.east
FROM old_test_city c WHERE a.city_id = c.id AND a.lat BETWEEN 35.66 AND 35.76 AND a.lng BETWEEN 51.36 AND 51.46;

UPDATE customers.addresses a SET lat = a.lat + c.north, lng = a.lng + c.east,
       full_text = replace(a.full_text, ', Tehran', ', Nain')
FROM old_test_city c WHERE a.city_id = c.id AND a.lat BETWEEN 35.66 AND 35.76 AND a.lng BETWEEN 51.36 AND 51.46;

UPDATE ordering.orders o SET restaurant_lat = o.restaurant_lat + c.north, restaurant_lng = o.restaurant_lng + c.east,
       address_location = ST_Translate(o.address_location, c.east, c.north),
       address_full_text = replace(o.address_full_text, ', Tehran', ', Nain')
FROM old_test_city c WHERE o.address_city_id = c.id
    AND o.restaurant_lat BETWEEN 35.66 AND 35.76 AND o.restaurant_lng BETWEEN 51.36 AND 51.46;

UPDATE geo.service_zones z SET name = f.feature->'properties'->>'zone',
       area = ST_Multi(ST_SetSRID(ST_GeomFromGeoJSON(f.feature->'geometry'), 4326))
FROM old_test_city c, (SELECT jsonb_array_elements(content->'features') AS feature FROM geo_seed) f
WHERE z.city_id = c.id AND z.id = (f.feature->'properties'->>'zoneId')::uuid;

UPDATE geo.cities city SET name = f.feature->'properties'->>'city',
       center = ST_SetSRID(ST_MakePoint(
           (f.feature->'properties'->'center'->>0)::double precision,
           (f.feature->'properties'->'center'->>1)::double precision), 4326),
       delivery_radius_km = (f.feature->'properties'->>'radiusKm')::double precision, is_active = true
FROM old_test_city c, (SELECT jsonb_array_elements(content->'features') AS feature FROM geo_seed) f
WHERE city.id = c.id AND c.id = (f.feature->'properties'->>'cityId')::uuid;
SQL
    cat <<'SQL'
CREATE TEMP TABLE catalog_seed (content jsonb) ON COMMIT DROP;
COPY catalog_seed FROM STDIN;
SQL
    tr -d '\r\n' < deploy/db/seed/catalog-dev.json
    printf '\n\\.\n'
    cat <<'SQL'
CREATE TEMP VIEW seed_restaurants AS
SELECT r.* FROM catalog_seed s CROSS JOIN LATERAL jsonb_array_elements(s.content->'restaurants') AS r(data);

INSERT INTO identity.users (id, phone, status, created_at)
SELECT (data->>'managerId')::uuid, data->>'managerPhone', 'Active', CURRENT_TIMESTAMP
FROM seed_restaurants
ON CONFLICT DO NOTHING;

INSERT INTO catalog.cuisines (id, slug, title, sort, is_active)
SELECT (c->>'id')::uuid, c->>'slug', c->>'title', (c->>'sort')::int, true
FROM catalog_seed s CROSS JOIN LATERAL jsonb_array_elements(s.content->'cuisines') AS c
ON CONFLICT (id) DO NOTHING;

INSERT INTO catalog.restaurants (
    id, manager_user_id, city_id, name, search_text, address_text, lat, lng, status,
    is_open_switch, allow_cash, allow_extras, eta_min, eta_max, delivery_fee, min_order,
    commission_percent, rating, review_count, tags, weekly_hours, created_at
)
SELECT (data->>'id')::uuid, u.id, (data->>'cityId')::uuid, data->>'name', lower(data->>'name'),
       data->>'address', (data->'location'->>'lat')::double precision, (data->'location'->>'lng')::double precision,
       'Active', true, true, true, 30, 45, (data->>'deliveryFee')::bigint, 0,
       12, 0, 0, ARRAY[]::text[],
       (SELECT jsonb_agg(jsonb_build_object('Day', day, 'Open', true, 'From', '10:00:00', 'To', '23:30:00'))
        FROM generate_series(0, 6) AS day),
       CURRENT_TIMESTAMP
FROM seed_restaurants s JOIN identity.users u ON u.phone = s.data->>'managerPhone' AND u.status = 'Active'
ON CONFLICT DO NOTHING;

INSERT INTO catalog.restaurant_cuisines (restaurant_id, cuisine_id)
SELECT r.id, (s.data->>'cuisineId')::uuid
FROM seed_restaurants s JOIN catalog.restaurants r ON r.id = (s.data->>'id')::uuid
ON CONFLICT DO NOTHING;

INSERT INTO catalog.menu_categories (id, restaurant_id, label, sort, created_at)
SELECT (c.data->>'id')::uuid, r.id, c.data->>'label', c.ordinal::int, CURRENT_TIMESTAMP
FROM seed_restaurants s JOIN catalog.restaurants r ON r.id = (s.data->>'id')::uuid
CROSS JOIN LATERAL jsonb_array_elements(s.data->'categories') WITH ORDINALITY AS c(data, ordinal)
ON CONFLICT (id) DO NOTHING;

INSERT INTO catalog.foods (
    id, restaurant_id, category_id, name, search_text, price, available, option_groups,
    photo_status, created_at, updated_at
)
SELECT (f->>'id')::uuid, m.restaurant_id, m.id, f->>'name', lower(f->>'name'), (f->>'price')::bigint,
       true, '[]'::jsonb, 'None', CURRENT_TIMESTAMP, CURRENT_TIMESTAMP
FROM seed_restaurants s CROSS JOIN LATERAL jsonb_array_elements(s.data->'categories') AS c
JOIN catalog.menu_categories m ON m.id = (c->>'id')::uuid
CROSS JOIN LATERAL jsonb_array_elements(c->'foods') AS f
ON CONFLICT (id) DO NOTHING;

DROP VIEW seed_restaurants;
SQL
    cat <<'SQL'
-- E5: partners, fleets, documents and Sheba changes. Same transaction, idempotent.
CREATE TEMP TABLE onboarding_seed (content jsonb) ON COMMIT DROP;
COPY onboarding_seed FROM STDIN;
SQL
    # COPY text format unescapes backslashes ("\u062c" arrives as "u062c"), so each JSON backslash is
    # doubled first and COPY turns every pair back into the single one jsonb expects.
    tr -d '\r\n' < deploy/db/seed/onboarding-dev.json | sed 's/\\/\\\\/g'
    printf '\n\\.\n'
    cat <<'SQL'
-- One user per partner phone. Users the catalog seed already made are kept (matched by phone).
INSERT INTO identity.users (id, phone, status, created_at)
SELECT md5('onboarding-user:' || phone)::uuid, phone, 'Active', CURRENT_TIMESTAMP
FROM (
    SELECT value->>'phone' AS phone FROM onboarding_seed, jsonb_array_elements(content->'restaurants')
    UNION ALL
    SELECT value->>'phone' FROM onboarding_seed, jsonb_array_elements(content->'couriers')
    UNION ALL
    SELECT value->>'phone' FROM onboarding_seed, jsonb_array_elements(content->'fleets')
    UNION ALL
    SELECT driver->>'phone' FROM onboarding_seed, jsonb_array_elements(content->'fleets') fleet,
        jsonb_array_elements(fleet->'drivers') driver
) phones
ON CONFLICT DO NOTHING;

-- Document types (the table is empty in dev): stable ids from the key, labels from the JSON.
INSERT INTO content.doc_types (id, audience, label, hint, required, accept, max_mb, sort_order, is_active, key, stage)
SELECT md5('onboarding-doc-type:' || (type->>'audience') || ':' || (type->>'key'))::uuid,
       initcap(type->>'audience'), type->>'label', NULL, (type->>'required')::boolean,
       type->'accept', (type->>'maxMb')::int,
       row_number() OVER (PARTITION BY type->>'audience' ORDER BY type->>'key')::int, true,
       type->>'key', initcap(type->>'stage')
FROM onboarding_seed, jsonb_array_elements(content->'docTypes') type
ON CONFLICT DO NOTHING;

INSERT INTO onboarding.restaurant_applications
    (id, manager_user_id, status, name, address_text, lat, lng, city_id, sheba, allow_cash,
     reject_reason, submitted_at, decided_at)
SELECT md5('onboarding-restaurant:' || (rest->>'phone'))::uuid, user_row.id,
       CASE rest->>'status' WHEN 'active' THEN 'Active' WHEN 'rejected' THEN 'Rejected' ELSE 'Pending' END,
       rest->>'name', 'Development seed address 12', city_row.lat, city_row.lng, city_row.id,
       rest->>'sheba', true, rest->>'rejectReason', CURRENT_TIMESTAMP,
       CASE WHEN rest->>'status' IN ('active', 'rejected') THEN CURRENT_TIMESTAMP ELSE NULL END
FROM onboarding_seed, jsonb_array_elements(content->'restaurants') rest
JOIN identity.users user_row ON user_row.phone = rest->>'phone' AND user_row.status = 'Active'
CROSS JOIN (SELECT id, ST_Y(center::geometry) AS lat, ST_X(center::geometry) AS lng
            FROM geo.cities ORDER BY sort_order, id LIMIT 1) city_row
WHERE rest->>'status' <> 'new'
ON CONFLICT DO NOTHING;

-- The manager can prepare the menu right away: active seed rows already exist in catalog,
-- the others get a Pending restaurant (the unique manager index keeps this idempotent).
INSERT INTO catalog.restaurants (
    id, manager_user_id, city_id, name, search_text, address_text, lat, lng, status,
    is_open_switch, allow_cash, allow_extras, eta_min, eta_max, delivery_fee, min_order,
    commission_percent, rating, review_count, tags, weekly_hours, created_at
)
SELECT md5('onboarding-catalog-restaurant:' || (rest->>'phone'))::uuid, user_row.id, city_row.id,
       rest->>'name', lower(rest->>'name'), 'Development seed address 12', city_row.lat, city_row.lng,
       CASE WHEN rest->>'status' = 'active' THEN 'Active' ELSE 'Pending' END,
       true, true, true, 30, 45, 20000, 0, 12, 0, 0, ARRAY[]::text[],
       (SELECT jsonb_agg(jsonb_build_object('Day', day, 'Open', true, 'From', '10:00:00', 'To', '23:30:00'))
        FROM generate_series(0, 6) AS day),
       CURRENT_TIMESTAMP
FROM onboarding_seed, jsonb_array_elements(content->'restaurants') rest
JOIN identity.users user_row ON user_row.phone = rest->>'phone' AND user_row.status = 'Active'
CROSS JOIN (SELECT id, ST_Y(center::geometry) AS lat, ST_X(center::geometry) AS lng
            FROM geo.cities ORDER BY sort_order, id LIMIT 1) city_row
WHERE rest->>'status' <> 'new'
ON CONFLICT DO NOTHING;

INSERT INTO onboarding.couriers
    (id, user_id, fleet_id, name, national_id, plate, vehicle_type, sheba, status, reject_reason,
     is_active_in_fleet, created_at, city_id)
SELECT md5('onboarding-courier:' || (courier->>'phone'))::uuid, user_row.id, NULL, courier->>'name',
       courier->>'nationalId', courier->>'plate',
       CASE courier->>'vehicleType' WHEN 'car' THEN 'Car' ELSE 'Motorcycle' END,
       courier->>'sheba', initcap(courier->>'status'), courier->>'rejectReason', false, CURRENT_TIMESTAMP,
       city_row.id
FROM onboarding_seed, jsonb_array_elements(content->'couriers') courier
JOIN identity.users user_row ON user_row.phone = courier->>'phone'
CROSS JOIN (SELECT id FROM geo.cities ORDER BY sort_order, id LIMIT 1) city_row
WHERE courier->>'status' <> 'new'
ON CONFLICT DO NOTHING;

INSERT INTO onboarding.fleets (id, name, type, manager_user_id, status, sheba, created_at, city_id)
SELECT md5('onboarding-fleet:' || (fleet->>'phone'))::uuid, fleet->>'name',
       CASE fleet->>'type' WHEN 'taxi' THEN 'Taxi' ELSE 'MotorTeam' END,
       user_row.id, initcap(fleet->>'status'), NULL, CURRENT_TIMESTAMP, city_row.id
FROM onboarding_seed, jsonb_array_elements(content->'fleets') fleet
JOIN identity.users user_row ON user_row.phone = fleet->>'phone'
CROSS JOIN (SELECT id FROM geo.cities ORDER BY sort_order, id LIMIT 1) city_row
ON CONFLICT DO NOTHING;

INSERT INTO onboarding.couriers
    (id, user_id, fleet_id, name, vehicle_type, status, is_active_in_fleet, created_at, city_id)
SELECT md5('onboarding-driver:' || (driver->>'phone'))::uuid, driver_user.id,
       md5('onboarding-fleet:' || (fleet->>'phone'))::uuid, driver->>'name',
       CASE driver->>'vehicleType' WHEN 'car' THEN 'Car' ELSE 'Motorcycle' END,
       'Approved', (driver->>'active')::boolean, CURRENT_TIMESTAMP, city_row.id
FROM onboarding_seed, jsonb_array_elements(content->'fleets') fleet,
     jsonb_array_elements(fleet->'drivers') driver
JOIN identity.users driver_user ON driver_user.phone = driver->>'phone'
CROSS JOIN (SELECT id FROM geo.cities ORDER BY sort_order, id LIMIT 1) city_row
ON CONFLICT DO NOTHING;

-- Rows seeded before the city was set: the admin lists hide a partner without a city.
UPDATE onboarding.fleets SET city_id = (SELECT id FROM geo.cities ORDER BY sort_order, id LIMIT 1)
WHERE city_id IS NULL AND id IN (
    SELECT md5('onboarding-fleet:' || (fleet->>'phone'))::uuid
    FROM onboarding_seed, jsonb_array_elements(content->'fleets') fleet);

UPDATE onboarding.couriers SET city_id = (SELECT id FROM geo.cities ORDER BY sort_order, id LIMIT 1)
WHERE city_id IS NULL AND id IN (
    SELECT md5('onboarding-courier:' || (courier->>'phone'))::uuid
    FROM onboarding_seed, jsonb_array_elements(content->'couriers') courier
    UNION ALL
    SELECT md5('onboarding-driver:' || (driver->>'phone'))::uuid
    FROM onboarding_seed, jsonb_array_elements(content->'fleets') fleet,
        jsonb_array_elements(fleet->'drivers') driver);

-- One shared placeholder object for every seeded document; put any small PNG at
-- uploads/dev/seed-document.png in the bucket (e.g. with the AWS CLI) if signed URLs must resolve.
INSERT INTO media.uploads (id, owner_id, format, storage_key, size_bytes, width, height, created_at, public_image_key)
SELECT md5('onboarding-upload:' || (partner->>'phone') || ':' || (doc->>'docType'))::uuid, user_row.id,
       'Png', 'uploads/dev/seed-document.png', 70, 1, 1, CURRENT_TIMESTAMP, NULL
FROM (
    SELECT value AS partner FROM onboarding_seed, jsonb_array_elements(content->'restaurants')
    UNION ALL
    SELECT value FROM onboarding_seed, jsonb_array_elements(content->'couriers')
) rows
CROSS JOIN LATERAL jsonb_array_elements(rows.partner->'documents') doc
JOIN identity.users user_row ON user_row.phone = rows.partner->>'phone'
ON CONFLICT DO NOTHING;

INSERT INTO onboarding.partner_documents
    (id, owner_user_id, kind, doc_type_id, upload_id, status, reject_reason, expires_at,
     last_expiry_notice, submitted_at)
SELECT md5('onboarding-document:' || (partner->>'phone') || ':' || (doc->>'docType'))::uuid,
       user_row.id, rows.kind, doc_type.id,
       md5('onboarding-upload:' || (partner->>'phone') || ':' || (doc->>'docType'))::uuid,
       initcap(doc->>'status'), NULL,
       CASE WHEN doc ? 'expiresInDays' THEN CURRENT_DATE + (doc->>'expiresInDays')::int ELSE NULL END,
       NULL, CURRENT_TIMESTAMP
FROM (
    SELECT value AS partner, 'Restaurant' AS kind FROM onboarding_seed, jsonb_array_elements(content->'restaurants')
    UNION ALL
    SELECT value, 'Courier' FROM onboarding_seed, jsonb_array_elements(content->'couriers')
) rows
CROSS JOIN LATERAL jsonb_array_elements(rows.partner->'documents') doc
JOIN identity.users user_row ON user_row.phone = rows.partner->>'phone'
JOIN content.doc_types doc_type ON doc_type.key = doc->>'docType' AND doc_type.audience = rows.kind
ON CONFLICT DO NOTHING;

INSERT INTO onboarding.sheba_change_requests (id, user_id, kind, new_sheba, status, requested_at, decided_at)
SELECT md5('onboarding-sheba-change:' || (courier->>'phone'))::uuid, user_row.id, 'Courier',
       courier->'shebaChange'->>'newSheba', initcap(courier->'shebaChange'->>'status'),
       CURRENT_TIMESTAMP, NULL
FROM onboarding_seed, jsonb_array_elements(content->'couriers') courier
JOIN identity.users user_row ON user_row.phone = courier->>'phone'
WHERE courier ? 'shebaChange'
ON CONFLICT DO NOTHING;

CREATE TEMP TABLE ordering_seed (content jsonb) ON COMMIT DROP;
COPY ordering_seed FROM STDIN;
SQL
    tr -d '\r\n' < deploy/db/seed/ordering-dev.json
    printf '\n\\.\n'
    cat <<'SQL'
INSERT INTO identity.users (id, phone, status, created_at)
SELECT (content->'customer'->>'id')::uuid, content->'customer'->>'phone', 'Active', CURRENT_TIMESTAMP
FROM ordering_seed
ON CONFLICT DO NOTHING;

INSERT INTO customers.addresses (
    id, user_id, title, full_text, lat, lng, recipient_name, recipient_phone, city_id, created_at, updated_at
)
SELECT (content->'address'->>'id')::uuid, (content->'customer'->>'id')::uuid,
       content->'address'->>'title', content->'address'->>'fullText',
       (content->'address'->>'lat')::double precision, (content->'address'->>'lng')::double precision,
       content->'address'->>'recipientName', content->'address'->>'recipientPhone',
       (content->'address'->>'cityId')::uuid, CURRENT_TIMESTAMP, CURRENT_TIMESTAMP
FROM ordering_seed
ON CONFLICT DO NOTHING;

-- Order statuses are stored as the domain enum's PascalCase names; the seed uses contract names.
CREATE TEMP TABLE seed_orders ON COMMIT DROP AS
SELECT (o.data->>'id')::uuid AS id,
       o.data->>'number' AS number,
       (o.data->>'restaurantId')::uuid AS restaurant_id,
       replace(initcap(lower(replace(o.data->>'status', '_', ' '))), ' ', '') AS db_status,
       (o.data->>'placedAtOffsetMinutes')::int AS placed_offset,
       COALESCE((o.data->>'acceptDeadlineOffsetMinutes')::int, (o.data->>'placedAtOffsetMinutes')::int + 10) AS deadline_offset,
       (o.data->>'itemsTotal')::bigint AS items_total,
       (o.data->>'deliveryFee')::bigint AS delivery_fee,
       (o.data->>'total')::bigint AS total,
       (o.data->>'etaMin')::int AS eta_min,
       (o.data->>'etaMax')::int AS eta_max,
       o.data->>'rejectReasonLabel' AS reject_label,
       o.data->'events' AS events,
       s.content AS root
FROM ordering_seed s CROSS JOIN LATERAL jsonb_array_elements(s.content->'orders') AS o(data);

INSERT INTO ordering.orders (
    id, number, customer_user_id, restaurant_id, restaurant_name, restaurant_lat, restaurant_lng,
    commission_percent, status, step, pay_method, payment_status, address_id, address_title, address_full_text,
    address_plate, address_unit, address_location, address_city_id, recipient_name, recipient_phone, recipient_mode,
    items_total, delivery_fee, discount, total, eta_min, eta_max, prep_minutes, placed_at, accept_deadline,
    accepted_at, ready_at, handed_over_at, delivered_at, closed_at, cancel_reason_id, cancel_text,
    reject_reason_id, reject_reason_label, note, rated_at
)
SELECT o.id, o.number, (o.root->'customer'->>'id')::uuid, o.restaurant_id, r.name, r.lat, r.lng, r.commission_percent,
       o.db_status,
       CASE o.db_status WHEN 'Placed' THEN 0 WHEN 'Preparing' THEN 2 WHEN 'Ready' THEN 2 WHEN 'OnTheWay' THEN 3
                        WHEN 'Delivered' THEN 4 WHEN 'Rejected' THEN 2 ELSE 0 END,
       'cash',
       CASE o.db_status WHEN 'Delivered' THEN 'cash_collected' ELSE 'cash_due' END,
       (o.root->'address'->>'id')::uuid, o.root->'address'->>'title', o.root->'address'->>'fullText', NULL, NULL,
       ST_SetSRID(ST_MakePoint((o.root->'address'->>'lng')::double precision,
                               (o.root->'address'->>'lat')::double precision), 4326),
       (o.root->'address'->>'cityId')::uuid, o.root->'address'->>'recipientName',
       o.root->'address'->>'recipientPhone', 'self',
       o.items_total, o.delivery_fee, 0, o.total, o.eta_min, o.eta_max,
       CASE WHEN o.db_status IN ('Preparing', 'Ready', 'OnTheWay', 'Delivered') THEN 20 END,
       CURRENT_TIMESTAMP + o.placed_offset * interval '1 minute',
       CURRENT_TIMESTAMP + o.deadline_offset * interval '1 minute',
       CASE WHEN o.db_status IN ('Preparing', 'Ready', 'OnTheWay', 'Delivered')
            THEN CURRENT_TIMESTAMP + (o.placed_offset + 1) * interval '1 minute' END,
       CASE WHEN o.db_status IN ('Ready', 'OnTheWay', 'Delivered')
            THEN CURRENT_TIMESTAMP + (o.placed_offset + 2) * interval '1 minute' END,
       CASE WHEN o.db_status IN ('OnTheWay', 'Delivered')
            THEN CURRENT_TIMESTAMP + (o.placed_offset + 3) * interval '1 minute' END,
       CASE WHEN o.db_status = 'Delivered'
            THEN CURRENT_TIMESTAMP + (o.placed_offset + 4) * interval '1 minute' END,
       CASE WHEN o.db_status IN ('Delivered', 'Rejected', 'Expired', 'CanceledByCustomer')
            THEN CURRENT_TIMESTAMP + (o.placed_offset + 5) * interval '1 minute' END,
       CASE WHEN o.db_status = 'CanceledByCustomer' THEN 'mistake' END,
       NULL,
       CASE WHEN o.db_status = 'Rejected' THEN 'busy' END,
       o.reject_label, NULL, NULL
FROM seed_orders o JOIN catalog.restaurants r ON r.id = o.restaurant_id
ON CONFLICT (id) DO NOTHING;

INSERT INTO ordering.order_events (id, order_id, "from", "to", actor, actor_user_id, at, data)
SELECT (event->>'id')::uuid, o.id,
       CASE WHEN event->>'from' IS NULL THEN NULL
            ELSE replace(initcap(lower(replace(event->>'from', '_', ' '))), ' ', '') END,
       replace(initcap(lower(replace(event->>'to', '_', ' '))), ' ', ''),
       event->>'actor', NULL,
       CURRENT_TIMESTAMP + (event->>'atOffsetMinutes')::int * interval '1 minute', NULL
FROM seed_orders o CROSS JOIN LATERAL jsonb_array_elements(o.events) AS e(event)
ON CONFLICT (id) DO NOTHING;

-- Seeded numbers must not be handed out again.
SELECT setval('ordering.order_number_seq', GREATEST(
    (SELECT last_value FROM ordering.order_number_seq),
    (SELECT COALESCE(max(number::bigint), 1000) FROM ordering.orders)));

DROP TABLE seed_orders;
SQL
    cat <<'SQL'
-- E7: courier presence and two finished deliveries for the courier history page.
CREATE TEMP TABLE dispatch_seed (content jsonb) ON COMMIT DROP;
COPY dispatch_seed FROM STDIN;
SQL
    tr -d '\r\n' < deploy/db/seed/dispatch-dev.json
    printf '\n\\.\n'
    cat <<'SQL'
INSERT INTO dispatch.courier_presence (user_id, online, location, located_at, fleet_id, active_job_id)
SELECT user_row.id, (c.data->>'online')::boolean,
       ST_SetSRID(ST_MakePoint((c.data->>'lng')::double precision, (c.data->>'lat')::double precision), 4326)::geography,
       CURRENT_TIMESTAMP, NULL, NULL
FROM dispatch_seed s
CROSS JOIN LATERAL jsonb_array_elements(s.content->'couriers') AS c(data)
JOIN identity.users user_row ON user_row.phone = c.data->>'phone'
ON CONFLICT (user_id) DO UPDATE
SET online = EXCLUDED.online, location = EXCLUDED.location, located_at = EXCLUDED.located_at;

INSERT INTO dispatch.delivery_jobs (
    id, order_id, status, stage, courier_user_id, fleet_id, wave, order_status, cash_order,
    due_toman, earn_toman, cash_collected_toman, cash_mismatch, opened_at, assigned_at, delivered_at,
    canceled_at, stuck_reported_at)
SELECT (d.data->>'id')::uuid, (d.data->>'orderId')::uuid, 'delivered', NULL, user_row.id, NULL, 1, 'DELIVERED', true,
       (d.data->>'cashCollected')::bigint, (d.data->>'earn')::bigint, (d.data->>'cashCollected')::bigint, false,
       CURRENT_TIMESTAMP + ((d.data->>'atOffsetMinutes')::int - 20) * interval '1 minute',
       CURRENT_TIMESTAMP + ((d.data->>'atOffsetMinutes')::int - 10) * interval '1 minute',
       CURRENT_TIMESTAMP + (d.data->>'atOffsetMinutes')::int * interval '1 minute',
       NULL, NULL
FROM dispatch_seed s
CROSS JOIN LATERAL jsonb_array_elements(s.content->'deliveries') AS d(data)
JOIN identity.users user_row ON user_row.phone = d.data->>'courierPhone'
WHERE d.data->>'status' = 'delivered'
ON CONFLICT (id) DO NOTHING;
SQL
    cat <<'SQL'
CREATE TEMP TABLE promotions_seed (content jsonb) ON COMMIT DROP;
COPY promotions_seed FROM STDIN;
SQL
    tr -d '\r\n' < deploy/db/seed/promotions-dev.json
    printf '\n\\.\n'
    cat <<'SQL'
INSERT INTO promotions.promo_codes (
    id, code, kind, value, max_discount, min_items_total, starts_at, ends_at, per_user_limit,
    first_order_only, restaurant_ids, city_ids, visibility, title, sub, badge, funded_by, active)
SELECT (p->>'id')::uuid, p->>'code', p->>'kind', (p->>'value')::bigint, (p->>'maxDiscount')::bigint,
       (p->>'minItemsTotal')::bigint, (p->>'startsAt')::timestamptz, (p->>'endsAt')::timestamptz,
       (p->>'perUserLimit')::int, (p->>'firstOrderOnly')::bool,
       ARRAY(SELECT jsonb_array_elements_text(p->'restaurantIds')::uuid),
       ARRAY(SELECT jsonb_array_elements_text(p->'cityIds')::uuid),
       p->>'visibility', p->>'title', p->>'sub', p->>'badge', p->>'fundedBy', (p->>'active')::bool
FROM promotions_seed s CROSS JOIN LATERAL jsonb_array_elements(s.content->'promoCodes') AS p
ON CONFLICT DO NOTHING;

INSERT INTO promotions.campaigns (
    id, title, text, image_url, restaurant_ids, city_ids, starts_at, ends_at, show_on_home, priority, badge_text, badge_tone)
SELECT (c->>'id')::uuid, c->>'title', c->>'text', c->>'imageUrl',
       ARRAY(SELECT jsonb_array_elements_text(c->'restaurantIds')::uuid),
       ARRAY(SELECT jsonb_array_elements_text(c->'cityIds')::uuid),
       (c->>'startsAt')::timestamptz, (c->>'endsAt')::timestamptz, (c->>'showOnHome')::bool,
       (c->>'priority')::int, c->>'badgeText', c->>'badgeTone'
FROM promotions_seed s CROSS JOIN LATERAL jsonb_array_elements(s.content->'campaigns') AS c
ON CONFLICT DO NOTHING;

CREATE TEMP TABLE reviews_seed (content jsonb) ON COMMIT DROP;
COPY reviews_seed FROM STDIN;
SQL
    tr -d '\r\n' < deploy/db/seed/reviews-dev.json
    printf '\n\\.\n'
    cat <<'SQL'
INSERT INTO reviews.banned_terms (term)
SELECT jsonb_array_elements_text(content->'bannedTerms') FROM reviews_seed
ON CONFLICT DO NOTHING;
COMMIT;
SQL
} | docker exec -i "$db_id" psql -X -v ON_ERROR_STOP=1 -U postgres -d dokoon
