# ماتریس عملیات پنل ادمین

نسخهٔ فرانت `ce0acf65eb72f647b2bb20b8568be60a90f4fbaf` در `contracts/contracts.lock` پین شده است. این فهرست مرز کار KAN-66 را ثبت می‌کند. وضعیت هر ردیف نوع قرارداد و شرط فعال‌سازی را نشان می‌دهد. پوشش واقعی API در تست HTTP هر تسک تأیید می‌شود.

- `Frontend` مسیر مصرف‌شدهٔ پنل است. شکل خطا `application/json` با `code`، `message` و `details` مطابق YAML فرانت است. `Capability` به معنای نشست ادمین فعال به همراه permission صریح همان عملیات است. `Unmarked` یعنی YAML علامت نقش یا شهر ندارد. برای عملیات داده‌محور، نقش و شهر باید پیش از فعال‌سازی تعیین شوند.
- `Supplement` مسیرهای افزودهٔ مصوب مشروط است. شکل خطا `application/problem+json` و اعتبارسنجی `422` مطابق پیش‌نویس بک‌اند است. `City` یعنی حوزه از انتساب معتبر ادمین به دست می‌آید. `Pending scope` یعنی نگاشت شهر و نقش باید پیش از فعال‌سازی مشخص شود. مجوزهای دارای وضعیت `Permission registration pending` نیاز به ثبت صریح در Identity دارند.
- `Legacy payments` مسیرهای عملیاتی فعلی پرداخت با `payments.manage` و `application/problem+json` هستند. رفتار درخواست بازپرداخت پنل در مسیرهای جدید مستقل از ثبت تکمیل صف قدیمی است. تغییر مجوز، خروجی و محدودهٔ این مسیرهای قدیمی باید با سازگاری مصرف‌کننده انجام شود.
- `Browser/legacy` نوع انتقال و وضعیت را از شاخهٔ KAN-30 و `liveFeed.ts` می‌گیرد. وضعیت‌هایی که در YAML نیستند با تست جداگانهٔ همان قابلیت تأیید می‌شوند.

| منبع | عملیات | مالک | policy | محدوده | وضعیت‌های HTTP قراردادی | وضعیت تحویل |
| --- | --- | --- | --- | --- | --- | --- |
| Frontend | `POST /admin/auth/login` | KAN-30 | Anonymous challenge | Identity | `200,400,401,423,429` | Password-first |
| Frontend | `POST /admin/auth/otp/verify` | KAN-30 | Anonymous challenge | Identity | `200,400,401,423,429` | Cookie + CSRF issuance |
| Frontend | `POST /admin/auth/otp/resend` | KAN-30 | Anonymous challenge | Identity | `200,401,429` | Challenge cooldown |
| Frontend | `POST /admin/auth/refresh` | KAN-30 | Admin session | Identity | `204,401` | Cookie + CSRF |
| Frontend | `POST /admin/auth/logout` | KAN-30 | Admin session | Identity | `204` | Frontend baseline |
| Frontend | `POST /admin/auth/password` | KAN-30 | Setup token | Identity | `200,401,422` | Frontend baseline |
| Frontend | `GET /admin/me` | KAN-30 | Admin session | Identity | `200,401` | Frontend baseline |
| Frontend | `GET /admin/cities` | KAN-72 | Capability | City | `200,401` | Frontend baseline |
| Frontend | `GET /admin/banner-destinations` | KAN-72 | Capability | City | `200,401` | Frontend baseline |
| Frontend | `GET /admin/banners` | KAN-72 | Capability | City | `200,401` | Frontend baseline |
| Frontend | `POST /admin/banners` | KAN-72 | Capability | City | `201,400,403` | Frontend baseline |
| Frontend | `PUT /admin/banners/{id}` | KAN-72 | Capability | City | `200,400,403,404` | Frontend baseline |
| Frontend | `POST /admin/banners/{id}/status` | KAN-72 | Capability | City | `200,403,409` | Frontend baseline |
| Frontend | `POST /admin/uploads/banner-image` | KAN-72 | Capability | Unmarked | `201,400,413` | Frontend baseline |
| Frontend | `GET /admin/discount-codes` | KAN-72 | Capability | City | `200,401` | Frontend baseline |
| Frontend | `POST /admin/discount-codes` | KAN-72 | Capability | City | `201,400,403,409` | Frontend baseline |
| Frontend | `POST /admin/discount-codes/preview` | KAN-72 | Capability | City | `200,400` | Frontend baseline |
| Frontend | `POST /admin/discount-codes/{id}/status` | KAN-72 | Capability | City | `200,403,409` | Frontend baseline |
| Frontend | `GET /admin/discount-codes/{id}/usage` | KAN-72 | Capability | City | `200,403,404` | Frontend baseline |
| Frontend | `GET /admin/dashboard` | KAN-73 | Capability | City | `200,401` | Frontend baseline |
| Frontend | `GET /admin/orders/live` | KAN-70 | Capability | City | `200,401` | Match WS scope |
| Frontend | `GET /admin/settings/order-limits` | KAN-72 | Capability | Unmarked | `200,401` | Frontend baseline |
| Frontend | `PUT /admin/settings/order-limits` | KAN-72 | Super + capability | All cities | `200,400,403,409` | Frontend baseline |
| Frontend | `GET /admin/settings/general` | KAN-72 | Super + capability | All cities | `200,403` | Frontend baseline |
| Frontend | `PUT /admin/settings/general` | KAN-72 | Super + capability | All cities | `200,400,403,409` | Frontend baseline |
| Frontend | `GET /admin/settings/dispatch` | KAN-72 | Super + capability | All cities | `200,403` | Frontend baseline |
| Frontend | `PUT /admin/settings/dispatch` | KAN-72 | Super + capability | All cities | `200,400,403,409` | Frontend baseline |
| Frontend | `GET /admin/settings/fault-costs` | KAN-72 | Super + capability | All cities | `200,403` | Frontend baseline |
| Frontend | `PUT /admin/settings/fault-costs` | KAN-72 | Super + capability | All cities | `200,400,403,409` | Frontend baseline |
| Frontend | `GET /admin/settings/order-pauses` | KAN-72 | Capability | City | `200,401` | Frontend baseline |
| Frontend | `PUT /admin/settings/order-pauses/{cityId}` | KAN-72 | Super + capability | All cities | `200,400,403,404,409` | Frontend baseline |
| Frontend | `GET /admin/orders` | KAN-70 | Capability | City | `200,400,401` | Frontend baseline |
| Frontend | `GET /admin/orders/{id}` | KAN-70 | Capability | City | `200,403,404` | Frontend baseline |
| Frontend | `POST /admin/orders/{id}/cancel` | KAN-70 | Capability | City | `200,400,403,409` | Frontend baseline |
| Frontend | `PUT /admin/orders/{id}/courier` | KAN-70 | Capability | City | `200,400,403,409` | Risk confirmation pending |
| Frontend | `POST /admin/orders/{id}/calls` | KAN-70 | Capability | City | `201,400,403` | Frontend baseline |
| Frontend | `GET /admin/audit` | KAN-73 | Super + capability | All cities | `200,400,403` | Frontend baseline |
| Frontend | `GET /admin/audit/facets` | KAN-73 | Super + capability | All cities | `200,403` | Frontend baseline |
| Frontend | `POST /admin/audit/exports` | KAN-73 | Capability | City | `204,400` | Audit before delivery |
| Frontend | `GET /admin/exports/{list}` | KAN-73 | Capability | City | `200,403,404` | Limited masked rows |
| Frontend | `GET /admin/registration-requests` | KAN-68 | Capability | City | `200,403` | Frontend baseline |
| Frontend | `GET /admin/registration-requests/{id}` | KAN-68 | Capability | City | `200,403,404` | Frontend baseline |
| Frontend | `POST /admin/registration-requests/{id}/documents/{docKey}/view-url` | KAN-68 | Capability | City | `200,403,404` | Frontend baseline |
| Frontend | `POST /admin/registration-requests/{id}/decision` | KAN-68 | Capability | City | `200,400,403,409` | Frontend baseline |
| Frontend | `GET /admin/customers` | KAN-67 | Capability | City | `200,403` | Frontend baseline |
| Frontend | `GET /admin/customers/{id}` | KAN-67 | Capability | City | `200,403,404` | Frontend baseline |
| Frontend | `PUT /admin/customers/{id}/block` | KAN-67 | Capability | City | `200,400,403,409` | Frontend baseline |
| Frontend | `GET /admin/sheba-requests` | KAN-68 | Super + capability | All cities | `200,403` | Frontend baseline |
| Frontend | `POST /admin/sheba-requests/{id}/decision` | KAN-68 | Super + capability | All cities | `200,400,403,409` | Frontend baseline |
| Frontend | `GET /admin/dish-photos` | KAN-68 | Capability | City | `200,403` | Frontend baseline |
| Frontend | `POST /admin/dish-photos/{id}/decision` | KAN-68 | Capability | City | `200,400,403,409` | Frontend baseline |
| Frontend | `GET /admin/couriers` | KAN-69 | Capability | City | `200,403` | Frontend baseline |
| Frontend | `GET /admin/couriers/{id}` | KAN-69 | Capability | City | `200,403,404` | Frontend baseline |
| Frontend | `PUT /admin/couriers/{id}/suspension` | KAN-69 | Capability | City | `200,400,403,409` | Frontend baseline |
| Frontend | `GET /admin/restaurants` | KAN-68 | Capability | City | `200,403` | Frontend baseline |
| Frontend | `GET /admin/restaurants/{id}` | KAN-68 | Capability | City | `200,403,404` | Frontend baseline |
| Frontend | `PUT /admin/restaurants/{id}/suspension` | KAN-68 | Capability | City | `200,400,403,409` | Frontend baseline |
| Frontend | `GET /admin/restaurants/{id}/delivery` | KAN-68 | Capability | City | `200,403,404` | Frontend baseline |
| Frontend | `PUT /admin/restaurants/{id}/delivery` | KAN-68 | Capability | City | `200,400,403,409` | Frontend baseline |
| Frontend | `PUT /admin/restaurants/{id}/finance-overrides` | KAN-73 | Super + capability | All cities | `200,400,403` | Frontend baseline |
| Frontend | `GET /admin/settings/finance` | KAN-73 | Super + capability | All cities | `200` | Frontend baseline |
| Frontend | `PUT /admin/settings/finance` | KAN-73 | Super + capability | All cities | `200,400,403` | Frontend baseline |
| Frontend | `GET /admin/finance-overrides` | KAN-73 | Super + capability | All cities | `200` | Frontend baseline |
| Frontend | `GET /admin/reports/commission` | KAN-73 | Capability | City | `200,400` | Frontend baseline |
| Frontend | `GET /admin/restaurant-debts` | KAN-73 | Capability | City | `200` | Frontend baseline |
| Frontend | `POST /admin/orders/{id}/refunds` | KAN-73 | Capability | City | `201,400,403,409` | Frontend baseline |
| Frontend | `GET /admin/settlements` | KAN-73 | Capability | City | `200,400` | Frontend baseline |
| Frontend | `POST /admin/settlements/{id}/copy` | KAN-73 | Capability | Unmarked | `200,404` | Frontend baseline |
| Frontend | `POST /admin/settlements/{id}/payout` | KAN-73 | Capability | Unmarked | `200,400,403,409` | Frontend baseline |
| Frontend | `GET /admin/gateways` | KAN-73 | Super + capability | All cities | `200` | Frontend baseline |
| Frontend | `POST /admin/gateways` | KAN-73 | Super + capability | All cities | `201,400,403` | Frontend baseline |
| Frontend | `PUT /admin/gateways/{id}` | KAN-73 | Super + capability | All cities | `200,400,404` | Frontend baseline |
| Frontend | `POST /admin/gateways/{id}/test` | KAN-73 | Super + capability | All cities | `200,404` | Frontend baseline |
| Frontend | `POST /admin/gateways/{id}/status` | KAN-73 | Super + capability | All cities | `200,409` | Frontend baseline |
| Frontend | `POST /admin/gateways/{id}/default` | KAN-73 | Super + capability | All cities | `200,409` | Frontend baseline |
| Frontend | `POST /admin/gateways/{id}/archive` | KAN-73 | Super + capability | All cities | `204,409` | Frontend baseline |
| Frontend | `GET /admin/payments` | KAN-73 | Capability | City | `200` | Frontend baseline |
| Frontend | `GET /admin/payments/{id}` | KAN-73 | Capability | City | `200,404` | Frontend baseline |
| Frontend | `POST /admin/payments/{id}/inquiry` | KAN-73 | Capability | City | `200,404,409` | Frontend baseline |
| Frontend | `POST /admin/payments/{id}/refunds` | KAN-73 | Capability | City | `201,400,403,404,409` | Frontend baseline |
| Frontend | `GET /admin/support/tickets` | KAN-73 | Capability | City | `200` | Frontend baseline |
| Frontend | `GET /admin/support/tickets/{id}` | KAN-73 | Capability | City | `200,403,404` | Frontend baseline |
| Frontend | `POST /admin/support/tickets/{id}/messages` | KAN-73 | Capability | City | `201,400,403` | Frontend baseline |
| Frontend | `POST /admin/support/tickets/{id}/notes` | KAN-73 | Capability | City | `201,403` | Frontend baseline |
| Frontend | `POST /admin/support/tickets/{id}/archive` | KAN-73 | Capability | City | `204,403` | Frontend baseline |
| Frontend | `GET /admin/support/reasons` | KAN-73 | Capability | Unmarked | `200` | Frontend baseline |
| Frontend | `GET /admin/support/settings` | KAN-73 | Capability | City | `200` | Frontend baseline |
| Frontend | `PUT /admin/support/settings` | KAN-73 | Super + capability | All cities | `200,400,403,409` | Frontend baseline |
| Frontend | `GET /admin/city-settings` | KAN-72 | Super + capability | All cities | `200,403` | Frontend baseline |
| Frontend | `POST /admin/city-settings` | KAN-72 | Super + capability | All cities | `201,400,403,409` | Frontend baseline |
| Frontend | `PUT /admin/city-settings/{id}` | KAN-72 | Super + capability | All cities | `200,400,403,404,409` | Frontend baseline |
| Frontend | `GET /admin/admins` | KAN-72 | Super + capability | All cities | `200,403` | Frontend baseline |
| Frontend | `POST /admin/admins` | KAN-72 | Super + capability | All cities | `201,400,403,409` | Frontend baseline |
| Frontend | `POST /admin/admins/{id}/status` | KAN-72 | Super + capability | All cities | `200,400,403,404,409` | Frontend baseline |
| Frontend | `POST /admin/auth/otp/request` | KAN-30 | Anonymous challenge | Identity | `200,429` | Frontend baseline |
| Frontend | `POST /admin/auth/verify` | KAN-30 | Anonymous challenge | Identity | `200,401,429` | Frontend baseline |
| Frontend | `POST /admin/auth/password/change` | KAN-30 | Admin session | Identity | `204,401,422` | Frontend baseline |
| Frontend | `GET /admin/fleets` | KAN-69 | Capability | City | `200,403` | Frontend baseline |
| Frontend | `POST /admin/fleets` | KAN-69 | Capability | City | `201,400,403,409` | Frontend baseline |
| Frontend | `PUT /admin/fleets/{id}/suspension` | KAN-69 | Capability | City | `204,400,403` | Frontend baseline |
| Frontend | `PUT /admin/fleets/{id}/commission` | KAN-69 | Super + capability | All cities | `200,403,404` | Frontend baseline |
| Frontend | `GET /admin/payout-accounts/{kind}/{id}` | KAN-69 | Super + capability | All cities | `200,404` | Frontend baseline |
| Frontend | `PUT /admin/payout-accounts/{kind}/{id}` | KAN-69 | Super + capability | All cities | `200,409,422` | Frontend baseline |
| Frontend | `POST /admin/payout-accounts/{kind}/{id}/reveal` | KAN-69 | Super + capability | All cities | `200,409` | Frontend baseline |
| Frontend | `POST /admin/settlements/restaurants/{id}/finalize` | KAN-73 | Capability | City | `200,400,403,409` | Frontend baseline |
| Frontend | `POST /admin/settlements/couriers/{id}/finalize` | KAN-73 | Capability | City | `200,400,403,404,409` | Frontend baseline |
| Frontend | `GET /admin/payments/refunds` | KAN-73 | Capability | City | `200,400,403` | Frontend baseline |
| Frontend | `POST /admin/payments/refunds/{id}/complete` | KAN-73 | Capability | City | `200,400,404,409` | Frontend baseline |
| Frontend | `GET /admin/reviews` | KAN-71 | Capability | City | `200,400,403` | Frontend baseline |
| Frontend | `POST /admin/reviews/{id}/decision` | KAN-71 | Capability | City | `204,400,404,409` | Frontend baseline |
| Frontend | `GET /admin/settings/review-moderation` | KAN-71 | Super + capability | All cities | `200,403` | Frontend baseline |
| Frontend | `PUT /admin/settings/review-moderation` | KAN-71 | Super + capability | All cities | `200,400,403` | Frontend baseline |
| Frontend | `GET /admin/content/pages/{slug}` | KAN-72 | Super + capability | All cities | `200,403,404` | Frontend baseline |
| Frontend | `PUT /admin/content/pages/{slug}` | KAN-72 | Super + capability | All cities | `200,400,403` | Frontend baseline |
| Frontend | `PUT /admin/content/pages/partner-terms` | KAN-72 | Super + capability | All cities | `200,400,403,409` | Frontend baseline |
| Frontend | `GET /admin/content/faqs` | KAN-72 | Super + capability | All cities | `200,403` | Frontend baseline |
| Frontend | `PUT /admin/content/faqs` | KAN-72 | Super + capability | All cities | `200,400,403` | Frontend baseline |
| Supplement | `GET /admin/customers/{id}/orders` | KAN-67 | `users.view` | City | `200,401,403,404,422,429` | Conditional supplement |
| Supplement | `POST /admin/customers/{id}/deletion-requests` | KAN-67 | `users.ban` | City | `202,400,401,403,404,409,422,429` | Conditional supplement |
| Supplement | `POST /admin/restaurants/{id}/archive` | KAN-68 | `partners.review` | City | `204,400,401,403,404,409,422,429` | Conditional supplement |
| Supplement | `POST /admin/restaurants/{id}/forced-closure` | KAN-68 | `partners.review` | City | `204,400,401,403,404,409,422,429` | Conditional supplement |
| Supplement | `GET /admin/couriers/document-expirations` | KAN-69 | `partners.review` | Pending scope | `200,401,403,422,429` | Scope decision pending |
| Supplement | `GET /admin/fleets` | KAN-69 | `fleets.manage` | Pending scope | `200,401,403,422,429` | Permission registration pending |
| Supplement | `POST /admin/fleets` | KAN-69 | `fleets.manage` | Pending scope | `201,400,401,403,409,422,429` | Permission registration pending |
| Supplement | `GET /admin/order-reports` | KAN-70 | `orders.reports.manage` | City | `200,401,403,422,429` | Permission registration pending |
| Supplement | `POST /admin/order-reports/{id}/resolution` | KAN-70 | `orders.reports.manage` | City | `204,400,401,403,404,409,422,429` | Permission registration pending |
| Supplement | `GET /admin/reviews` | KAN-71 | `reviews.manage` | City | `200,401,403,422,429` | Permission registration pending |
| Supplement | `POST /admin/reviews/{id}/decision` | KAN-71 | `reviews.manage` | City | `204,400,401,403,404,409,422,429` | Permission registration pending |
| Supplement | `GET /admin/settings/review-moderation` | KAN-71 | `reviews.manage` | All cities (super) | `200,401,403,429` | Permission registration pending |
| Supplement | `PUT /admin/settings/review-moderation` | KAN-71 | `reviews.manage` | All cities (super) | `200,400,401,403,409,422,429` | Permission registration pending |
| Supplement | `GET /admin/campaigns` | KAN-72 | `campaigns.manage` | Pending scope | `200,401,403,422,429` | Permission registration pending |
| Supplement | `POST /admin/campaigns` | KAN-72 | `campaigns.manage` | Pending scope | `201,400,401,403,409,422,429` | Permission registration pending |
| Supplement | `PUT /admin/campaigns/{id}` | KAN-72 | `campaigns.manage` | Pending scope | `200,400,401,403,404,409,422,429` | Permission registration pending |
| Supplement | `POST /admin/cities` | KAN-72 | `zones.manage` | Pending scope | `201,400,401,403,409,422,429` | Scope decision pending |
| Supplement | `PUT /admin/cities/{id}` | KAN-72 | `zones.manage` | Pending scope | `200,400,401,403,404,409,422,429` | Scope decision pending |
| Supplement | `GET /admin/cities/{id}/delivery-zones` | KAN-72 | `zones.manage` | Pending scope | `200,401,403,404,422,429` | Scope decision pending |
| Supplement | `POST /admin/cities/{id}/delivery-zones` | KAN-72 | `zones.manage` | Pending scope | `201,400,401,403,404,409,422,429` | Scope decision pending |
| Supplement | `PUT /admin/cities/{id}/delivery-zones/{zoneId}` | KAN-72 | `zones.manage` | Pending scope | `200,400,401,403,404,409,422,429` | Scope decision pending |
| Supplement | `GET /admin/content/pages/{slug}` | KAN-72 | `content.manage` | All cities (super) | `200,401,403,404,429` | Conditional supplement |
| Supplement | `PUT /admin/content/pages/{slug}` | KAN-72 | `content.manage` | All cities (super) | `200,400,401,403,404,409,422,429` | Conditional supplement |
| Supplement | `GET /admin/content/faqs` | KAN-72 | `content.manage` | All cities (super) | `200,401,403,429` | Conditional supplement |
| Supplement | `PUT /admin/content/faqs` | KAN-72 | `content.manage` | All cities (super) | `200,400,401,403,409,422,429` | Conditional supplement |
| Supplement | `GET /admin/config-lists/{key}` | KAN-72 | `content.manage` | All cities (super) | `200,401,403,404,429` | Conditional supplement |
| Supplement | `PUT /admin/config-lists/{key}` | KAN-72 | `content.manage` | All cities (super) | `200,400,401,403,404,409,422,429` | Conditional supplement |
| Supplement | `GET /admin/app/config` | KAN-72 | `content.manage` | All cities (super) | `200,401,403,429` | Conditional supplement |
| Supplement | `PUT /admin/app/config` | KAN-72 | `content.manage` | All cities (super) | `200,400,401,403,409,422,429` | Conditional supplement |
| Supplement | `GET /admin/payments/reconciliation` | KAN-73 | `payments.manage` | Pending scope | `200,401,403,422,429` | Scope decision pending |
| Supplement | `GET /admin/courier-cash-balances` | KAN-73 | `payments.manage` | Pending scope | `200,401,403,422,429` | Scope decision pending |
| Supplement | `GET /admin/partner-applications` | KAN-73 | `support.manage` | Pending scope | `200,401,403,422,429` | Permission registration pending |
| Supplement | `POST /admin/partner-applications/{id}/resolution` | KAN-73 | `support.manage` | Pending scope | `204,400,401,403,404,409,422,429` | Permission registration pending |
| Supplement | `POST /admin/notification-broadcasts` | KAN-73 | `notifications.broadcast` | Pending scope | `202,400,401,403,409,422,429` | Permission registration pending |
| Supplement | `GET /admin/notification-broadcasts/{id}` | KAN-73 | `notifications.broadcast` | Pending scope | `200,401,403,404,429` | Permission registration pending |
| Legacy payments | `GET /admin/payments/refunds` | KAN-73 | `payments.manage` | Existing privileged policy | `200,401,403,422,429` | Legacy compatibility |
| Legacy payments | `POST /admin/payments/refunds/{id}/complete` | KAN-73 | `payments.manage` | Existing privileged policy | `200,401,403,404,409,422,429` | Legacy compatibility |
| Browser/legacy | `WS /admin/orders/live/stream` | KAN-70 | Admin session + order capability | City | `101,401,403` | Same scope as snapshot; handshake and expiry tests |
| Browser/legacy | `POST /admin/auth/otp/request` | KAN-30 | Throttled legacy OTP request | Identity | See Identity tests | Legacy compatibility |
| Browser/legacy | `POST /admin/auth/verify` | KAN-30 | Legacy OTP + password | Identity | See Identity tests | Legacy compatibility |
| Browser/legacy | `POST /admin/auth/password` | KAN-30 | One-time setup token | Identity | See Identity tests | First-password legacy flow |
| Browser/legacy | `POST /admin/auth/password/change` | KAN-30 | Admin session + current password + fresh SMS | Identity | See Identity tests | Browser integration pending |
