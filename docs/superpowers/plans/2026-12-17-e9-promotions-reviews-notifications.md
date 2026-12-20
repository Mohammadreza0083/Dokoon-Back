# E9 تخفیف، نظر و اعلان (Promotions, Reviews, Notifications) — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: superpowers:subagent-driven-development یا superpowers:executing-plans. هر تسک به یک ساب‌ایجنت جدا داده می‌شود. بخش ۰ طرح E7 (`2026-12-12-e7-dispatch.md`، «روش کار ساب‌ایجنت‌ها»: فاز A اسکلت، فاز B تست، فاز C پیاده‌سازی بدون تغییر تست) **عیناً** این‌جا هم برقرار است؛ اول آن را بخوان. بالای فایل‌های اسکلت: `// TDD skeleton (E9)`. k6 زیر `perf/k6/{promotions,reviews,notifications}/`.

**Goal:** Epic E9 (KAN-13: B-43..B-46). مشتری کد تخفیف را در quote و سفارش اعمال می‌کند و کمپین‌ها و بنرها را می‌بیند. برای غذاهایی که خورده نظر عمومی ثبت می‌کند و نظرها از فیلتر خودکار می‌گذرند. مشتری و رستوران از تغییر سفارش‌ها اعلان درون‌اپ، پوش (FCM / Web Push) و برای رویدادهای حیاتی پیامک می‌گیرند.

**Architecture:** سه ماژول تازه طبق سند طراحی (بخش ۳): `Promotions` (schema `promotions`)، `Reviews` (schema `reviews`)، `Notifications` (schema `notifications`). Ordering برای قیمت تخفیف و رزرو آن به‌صورت هم‌زمان `Promotions.Contracts` را صدا می‌زند، چون quote باید در همان پاسخ تخفیف را نشان بدهد. باقی ارتباط‌ها رویداد outbox است: Promotions رزرو را با رویدادهای شکست سفارش آزاد می‌کند، Catalog امتیاز غذا را از `FoodRatingChanged` می‌گیرد و Notifications اعلان را از رویدادهای Ordering، Payments و Onboarding می‌سازد. ارسال هر اعلان (بلادرنگ، پوش، پیامک) کار یک مصرف‌کننده‌ی outbox داخل خود Notifications است که برای هر مقصد یک ردیف `deliveries` دارد، پس تلاش دوباره پیام تکراری نمی‌فرستد.

**Tech Stack:** همان E7/E8 + `Google.Apis.Auth` (Apache-2.0، فقط برای توکن OAuth سرویس‌اکانت FCM؛ مجوز را قبل از افزودن در `Directory.Packages.props` دوباره بررسی کن). Web Push (RFC 8291 + VAPID RFC 8292) **داخلی** با `ECDiffieHellman`، `HKDF`، `AesGcm` و `ECDsa` پیاده می‌شود، چون پکیج رایج `WebPush` مجوز MPL-2.0 دارد و مجاز نیست.

**Spec:** طراحی بخش‌های ۳ (Promotions/Reviews/Notifications)، ۵ (`PushProvider`، `SmsProvider`)، ۱۲ (rate-limit کد تخفیف و نظر) · `docs/TASKS-BACKEND.md` (B-43..B-46، تصمیم مالک ۳ در E7/E8: «پیامک + بلادرنگ درون‌اپ + FCM؛ پوش ایرانی نه»، تصمیم B-33/B-43: «کد نامعتبر سفارش را رد نمی‌کند») · `contracts/customer.yaml` (`/promos`، `/campaigns`، `/campaigns/{id}`، `Home.banners`، `RestaurantCard.badge/offer`، `Quote.promo`، `/foods/{id}/reviews`، `Food.rating/reviews`، `/notifications`، `/notifications/read`، `/me/devices`، `Settings.notifyOrders`) · `contracts/restaurant.yaml` (`/r/notifications`، `/r/notifications/read`، `/r/push/subscribe`، `x-realtime: notification.created`).

## Global Constraints
- همه‌ی قیود سراسری E7 (CLAUDE.md، بدون حرف فارسی در کد، `TimeProvider`، `Ids.New()`، مبلغ `long` تومان، لاگ بدون داده‌ی حساس، endpoint لاغر، validator برای هر request).
- **متن فارسی فقط داده است.** متن اعلان‌ها در `Notifications.Infrastructure/Templates/notification-templates.json` (embedded resource) با escape به شکل `\u06XX` نوشته می‌شود. متن کد تخفیف، کمپین و بنر از DB می‌آید و در E11 ادمین آن را مدیریت می‌کند. seed توسعه انگلیسی است. `scripts/verify-repo.sh` حرف فارسی را خارج از `.md` رد می‌کند.
- **توکن پوش راز است:** مثل `PushDevice` در Customers، با Data Protection رمز و با hash جست‌وجو می‌شود و هرگز به لاگ، exception یا پاسخ نمی‌رسد. کلید سرویس‌اکانت FCM و کلید خصوصی VAPID فقط از env می‌آیند: `Notifications__Fcm__ServiceAccountJson`، `Notifications__WebPush__PrivateKey`، `Notifications__WebPush__PublicKey`. در `.env.example` فقط `CHANGE_ME` می‌آید.
- لاگ هرگز متن نظر، کد تخفیف کامل (فقط ۲ نویسه‌ی اول)، موبایل، توکن یا endpoint پوش ندارد.
- پیامک فقط از `SmsProvider` موجود در Identity می‌رود (Kavenegar/sms.ir، پشت کلید تنظیمات) و با **قالب پنل** ارسال می‌شود (شناسه‌ی قالب از تنظیمات، متن قالب در پنل ارائه‌دهنده است).
- تنظیمات (validator شروع، fail-closed):

| کلید | پیش‌فرض | بازه/قاعده |
|---|---|---|
| `Promotions:FailedLookupLimit` | 10 | 3..50 کد نامعتبر برای هر کاربر در پنجره |
| `Promotions:FailedLookupWindowMinutes` | 10 | 1..60 |
| `Promotions:ReservationSweepMinutes` | 60 | 15..1440 (رزرو بی‌سفارش بعد از این مدت آزاد می‌شود) |
| `Reviews:AutoApprove` | `true` | bool (تصمیم باز ۲) |
| `Reviews:EligibilityDays` | 30 | 1..365 (تصمیم باز ۱) |
| `Notifications:RetentionDays` | 90 | 7..365 |
| `Notifications:MaxPushSubscriptionsPerRestaurant` | 10 | 1..50 |
| `Notifications:Fcm:ProjectId` | — | خالی یعنی FCM غیرفعال است (پیاده‌سازی `NullPushSender`) |
| `Notifications:Fcm:BaseUrl` | `https://fcm.googleapis.com` | absolute https |
| `Notifications:WebPush:Subject` | — | `mailto:` یا `https:`؛ خالی یعنی Web Push غیرفعال |
| `Notifications:Sms:Templates:<kind>` | — | شناسه‌ی قالب پنل؛ نبودنش یعنی آن نوع پیامک ندارد |

## Review Focus
1. **دو سفارش هم‌زمان با یک کد «یک بار برای هر کاربر»** ← فقط یکی تخفیف می‌گیرد و دیگری ۴۰۹ `PRICE_CHANGED` می‌گیرد تا quote دوباره بگیرد (T2، `PromoReservationConcurrencyTests`).
2. **سفارش تخفیف‌دار رد، لغو یا منقضی می‌شود یا پرداختش شکست می‌خورد** ← سهمیه‌ی کد به کاربر و سقف کل برمی‌گردد. سفارشی که هرگز ذخیره نشد هم پس از `ReservationSweepMinutes` آزاد می‌شود (T2).
3. **نظر با ارقام فارسی، فاصله یا نیم‌فاصله لابه‌لای شماره‌ی تلفن یا لینک** (`۰۹۱۲ ۳۴۵ ۶۷۸۹`، `t . me/x`، `www٫site٫ir`) ← پس از نرمال‌سازی گرفته می‌شود و نظر `Pending` می‌ماند (T3، `ReviewTextFilterTests`).
4. **outbox یک اعلان را دوباره پردازش می‌کند** (crash بعد از ارسال پوش به دستگاه اول) ← هیچ دستگاهی دو پوش نمی‌گیرد و پیامک دوبار نمی‌رود (T5، `NotificationDispatchIdempotencyTests`).
5. **توکن پوش منقضی** (FCM `UNREGISTERED`/۴۰۴، Web Push ۴۰۴/۴۱۰) ← همان دستگاه یا اشتراک حذف می‌شود، بقیه‌ی دستگاه‌ها پیام را می‌گیرند و اعلان «ناموفق» نمی‌شود (T5).

---

## ۱. مدل (قبل از هر کدی بفهم)

### ۱.۱ کد تخفیف
- `PromoCode`: `Code` (حروف بزرگ ASCII و رقم و `-`، ۳ تا ۲۰ نویسه؛ ورودی کاربر با `PersianText.NormalizeDigits` و `ToUpperInvariant` و trim نرمال می‌شود)، `Kind` (`percent` | `fixed`)، `Value` (percent: ۱..۱۰۰؛ fixed: تومان > ۰)، `MaxDiscount?` (فقط percent)، `MinItemsTotal` (پیش‌فرض ۰)، `StartsAt`، `EndsAt`، `TotalLimit?`، `PerUserLimit` (پیش‌فرض ۱)، `FirstOrderOnly`، `RestaurantIds` (`uuid[]`، خالی یعنی همه)، `CityIds` (`uuid[]`، خالی یعنی همه)، `Visibility` (`public` | `hidden`)، `Title`، `Sub`، `Badge`، `FundedBy` (`platform` | `restaurant`، پیش‌فرض `platform`، تصمیم باز ۳، فقط برای E10)، `Active`.
- **تخفیف** فقط روی `itemsTotal` است و شامل هزینه‌ی ارسال نمی‌شود. percent: `floor(itemsTotal × Value / 100)` با سقف `MaxDiscount`. fixed: `min(Value, itemsTotal)`. نتیجه هرگز از `itemsTotal` بیشتر نیست.
- **ترتیب بررسی و دلیل‌ها** (`Quote.promo.message` همین کد را می‌گیرد و فرانت آن را به متن فارسی نگاشت می‌کند): ناموجود یا `Active=false` ← `PROMO_INVALID`؛ `now < StartsAt` ← `PROMO_NOT_STARTED`؛ `now ≥ EndsAt` ← `PROMO_EXPIRED`؛ رستوران یا شهر خارج از فهرست ← `PROMO_NOT_APPLICABLE`؛ `FirstOrderOnly` و کاربر سفارش قبلی دارد ← `PROMO_FIRST_ORDER_ONLY`؛ `itemsTotal < MinItemsTotal` ← `PROMO_MIN_ORDER`؛ رزروهای فعال ≥ `TotalLimit` ← `PROMO_EXHAUSTED`؛ رزروهای فعال کاربر ≥ `PerUserLimit` ← `PROMO_USER_LIMIT`؛ بیش از `FailedLookupLimit` کد نامعتبر در پنجره ← بدون جست‌وجو `PROMO_INVALID` (جلوی حدس‌زدن کد را می‌گیرد).
- **«سفارش قبلی»** یعنی سفارشی در یکی از وضعیت‌های `PLACED`, `ACCEPTED`, `PREPARING`, `READY`, `ON_THE_WAY`, `DELIVERED`. این را Ordering حساب می‌کند و در `PromoContext.HasPriorOrder` می‌فرستد.
- **رزرو:** جدول `promo_reservations(id, promo_id, user_id, order_id unique, discount, status reserved|released, created_at)`. «رزرو فعال» یعنی `reserved`. رزرو در تراکنش Promotions با `SELECT ... FROM promotions.promo_codes WHERE id=@id FOR UPDATE` انجام می‌شود، پس دو سفارش هم‌زمان هر دو از سقف رد نمی‌شوند.
- **آزادسازی** (مصرف‌کننده‌ی Promotions، idempotent با inbox): `OrderCanceled`، `OrderExpired`، و `OrderStatusChanged` با `Status ∈ {REJECTED, PAYMENT_FAILED}`. `ReservationSweeper` (هر ۱۵ دقیقه) رزروهای `reserved` قدیمی‌تر از `ReservationSweepMinutes` را با `IOrderPaymentView.GetAsync` بررسی می‌کند. اگر سفارش وجود نداشته باشد یا در وضعیت پایانی ناموفق باشد، رزرو آزاد می‌شود.
- **مسابقه‌ی بین quote و ثبت سفارش:** اگر کد در quote معتبر بود و در رزرو ناموفق شد ← ۴۰۹ `PRICE_CHANGED` (کد موجود Ordering)، تا مشتری مبلغی بیشتر از آن‌چه دید نپردازد. quote بعدی `promo.status = err` نشان می‌دهد و طبق تصمیم B-33/B-43، سفارش بدون تخفیف ثبت می‌شود.

### ۱.۲ کمپین، بنر، نشان رستوران
- `Campaign`: `Title`، `Text`، `ImageUrl`، `RestaurantIds`، `CityIds` (خالی یعنی همه)، `StartsAt`، `EndsAt`، `ShowOnHome`، `Priority` (کوچک‌تر یعنی اول)، `BadgeText?`، `BadgeTone?` (`red|amber|green|ink`).
- `/campaigns` کمپین‌های فعال (`StartsAt ≤ now < EndsAt`) را به ترتیب `Priority` و سپس `StartsAt` نزولی برمی‌گرداند. `/campaigns/{id}` برای کمپین غیرفعال یا ناموجود ۴۰۴ `NOT_FOUND` برمی‌گرداند. هر دو مثل discovery در E4 برای مهمان هم باز هستند.
- `Home.banners` = کمپین‌های فعال با `ShowOnHome` برای شهر (حداکثر ۱۰). Catalog آن را از `ICampaignBanners` می‌گیرد.
- `RestaurantCard.badge`: نشان کمپین فعالی که آن رستوران را دارد، با کمترین `Priority`. `RestaurantCard.offer`: `Title` کد `public` فعالی که `RestaurantIds` آن شامل همین رستوران است، با بیشترین تخفیف اسمی. کدهای همه‌رستورانی offer نمی‌سازند. ruling ۴ طرح E4 به این ترتیب بسته می‌شود.

### ۱.۳ نظر غذا
- `FoodReview`: `FoodId`، `RestaurantId`، `UserId`، `AuthorName` (snapshot: اولین کلمه‌ی `Name` پروفایل مشتری، یا رشته‌ی خالی)، `Stars` ۱..۵، `Text?` ≤۵۰۰، `Status` (`Pending` | `Approved` | `Rejected` | `Removed`)، `Flags` (`banned_term`، `phone`، `link`)، `CreatedAt`. یک نظر برای هر (کاربر، غذا) ← ۴۰۹ `ALREADY_REVIEWED`.
- **فیلتر** روی `ReviewTextNormalizer.Normalize(text)`: `PersianText.Normalize` (ی/ک عربی، ارقام فارسی و عربی به لاتین)، حذف نیم‌فاصله و نویسه‌های کنترلی جهت (`‌`، `‏`، `‪..‮`)، کوچک‌کردن حروف. سپس:
  - `phone`: بعد از حذف فاصله، `-`، `.` و `_` بین ارقام، الگوی `(\+?98|0)?9\d{9}` یا هر دنباله‌ی ۸ رقم یا بیشتر.
  - `link`: `https?://`، `www.`، `t.me/`، `@` و پس از آن ≥۴ نویسه‌ی `[a-z0-9_]`، یا `[a-z0-9-]+\s*[.٫]\s*(ir|com|net|org|me|io|app|co)\b`.
  - `banned_term`: هر عبارت جدول `reviews.banned_terms` (نرمال‌شده با همان تابع) که به‌عنوان کلمه‌ی کامل یا زیررشته‌ی بدون فاصله آمده باشد. فهرست را E11 (B-55) مدیریت می‌کند. seed توسعه انگلیسی است.
- **وضعیت اولیه:** هر flag ← `Pending`. بدون flag ← `Approved` اگر `Reviews:AutoApprove`، وگرنه `Pending`. نظر بدون متن (فقط ستاره) هم از همین قاعده پیروی می‌کند.
- **صلاحیت** (`IReviewEligibility`، تصمیم باز ۱): پیاده‌سازی پیش‌فرض می‌گوید مشتری باید سفارش `DELIVERED`ی داشته باشد که این غذا در آن بوده و تحویلش در `EligibilityDays` روز اخیر بوده است، وگرنه ۴۰۳ `REVIEW_NOT_ALLOWED`.
- **آمار:** جدول `food_review_stats(food_id pk, count, sum, s1..s5)` فقط نظرهای `Approved` را می‌شمارد و هم‌زمان با هر تغییر وضعیت (در همان تراکنش) به‌روز می‌شود. هر تغییر رویداد `FoodRatingChanged(FoodId, Average, Count)` منتشر می‌کند و Catalog `Food.Rating`/`Food.ReviewCount` را به‌روز می‌کند. `Average` گرد به ۱ رقم اعشار است و برای `count = 0` صفر است.
- `GET /foods/{id}/reviews` = `ReviewPage {average, count, distribution: [s5,s4,s3,s2,s1], items, nextCursor}`. فقط `Approved` برگردانده می‌شود، به ترتیب `CreatedAt` و سپس `Id` نزولی، ۲۰ مورد در هر صفحه، با cursor مبهم (base64url از `createdAt|id`، به سبک cursor موجود در E7/T5). `userName = AuthorName`. غذای ناموجود ← ۴۰۴.

### ۱.۴ اعلان
- `Notification`: `Audience` (`customer` | `restaurant` | `courier`)، `RecipientId` (`userId` مشتری یا پیک، یا `restaurantId`)، `Kind`، `Title`، `Body`، `TargetScreen?`، `TargetId?`، `ReadAt?`، `CreatedAt`، `SourceEventId` (unique با `Kind`، پس اعلان تکراری از یک رویداد ساخته نمی‌شود).
- **جدول نوع‌ها** (پیش‌فرض؛ ستون پیامک تصمیم باز ۴ است و با `Notifications:Sms:Templates:<kind>` روشن می‌شود):

| `Kind` | رویداد منبع | مخاطب | درون‌اپ | بلادرنگ | پوش | پیامک پیشنهادی | target |
|---|---|---|---|---|---|---|---|
| `order_accepted` | `OrderStatusChanged` `ACCEPTED` | مشتری | ✓ | — | ✓ | — | `{screen: order, id}` |
| `order_ready_pickup` | `OrderStatusChanged` `READY` و `Fulfillment = pickup` | مشتری | ✓ | — | ✓ | — | order |
| `order_on_the_way` | `OrderStatusChanged` `ON_THE_WAY` | مشتری | ✓ | — | ✓ | — | order |
| `order_delivered` | `OrderStatusChanged` `DELIVERED` | مشتری | ✓ | — | ✓ | — | `{screen: rate, id}` |
| `order_rejected` | `OrderStatusChanged` `REJECTED` | مشتری | ✓ | — | ✓ | ✓ | order |
| `order_canceled_by_restaurant` | `OrderCanceled` `By = restaurant` | مشتری | ✓ | — | ✓ | ✓ | order |
| `order_expired` | `OrderExpired` با `PaymentStatus ∉ {pending, failed}` | مشتری | ✓ | — | ✓ | ✓ | order |
| `payment_refunded` | `PaymentRefunded` | مشتری | ✓ | — | ✓ | ✓ | order |
| `restaurant_new_order` | `OrderPlaced` | رستوران | ✓ | ✓ | ✓ (Web Push) | — | `{screen: order, id}` |
| `restaurant_order_canceled` | `OrderCanceled` `By = customer` | رستوران | ✓ | ✓ | ✓ | — | order |
| `restaurant_order_expired` | `OrderExpired` با سفارش `PLACED`‌شده | رستوران | ✓ | ✓ | — | — | order |
| `courier_document_expiring` | `CourierDocumentExpiring` | پیک | ✓ (فقط ذخیره؛ قرارداد پیک endpoint ندارد) | — | — | ✓ | `{screen: documents}` |

- **پوش مشتری** فقط وقتی می‌رود که `Settings.notifyOrders == true` باشد. درون‌اپ همیشه ذخیره می‌شود و پیامک تراکنشی است و تنظیمات را نگاه نمی‌کند.
- **بلادرنگ رستوران:** قاب `{"event": "notification.created", "data": Notification}` روی `RealtimeChannels.Restaurant(restaurantId)`، با همان شکل `Notification` قرارداد رستوران (`{id, title, text, createdAt, unread}`).
- **متن‌های پیشنهادی** (فقط این‌جا فارسی‌اند؛ در JSON به escape تبدیل کن). `{number}` شماره‌ی سفارش، `{restaurant}` نام رستوران و `{amount}` مبلغ با ارقام فارسی و جداکننده‌ی `٬` است (`PersianText.FormatToman(long)` تازه در SharedKernel):

| `Kind` | عنوان | متن |
|---|---|---|
| `order_accepted` | سفارش #{number} تأیید شد | {restaurant} سفارشت را پذیرفت و مشغول آماده‌کردنش است. |
| `order_ready_pickup` | سفارش #{number} آماده است | می‌توانی سفارشت را از {restaurant} تحویل بگیری. |
| `order_on_the_way` | سفارش #{number} در راه است | پیک سفارشت را تحویل گرفت و به سمتت می‌آید. |
| `order_delivered` | سفارش #{number} تحویل شد | نوش جان! به این سفارش امتیاز بده. |
| `order_rejected` | سفارش #{number} رد شد | {restaurant} نتوانست سفارشت را بپذیرد. |
| `order_canceled_by_restaurant` | سفارش #{number} لغو شد | {restaurant} سفارشت را لغو کرد. |
| `order_expired` | سفارش #{number} منقضی شد | رستوران در مهلت مقرر پاسخ نداد. |
| `payment_refunded` | بازگشت وجه سفارش #{number} | {amount} تومان به حسابت برمی‌گردد. |
| `restaurant_new_order` | سفارش جدید #{number} | یک سفارش تازه منتظر پذیرش است. |
| `restaurant_order_canceled` | سفارش #{number} لغو شد | مشتری سفارش را لغو کرد. |
| `restaurant_order_expired` | سفارش #{number} منقضی شد | سفارش در مهلت پذیرش تأیید نشد. |
| `courier_document_expiring` | مدرک شما رو به انقضاست | لطفاً مدرک را در اپ به‌روز کنید. |

- **ارسال:** ساختن اعلان در همان تراکنش رویداد outbox داخلی `NotificationCreated(NotificationId)` را ثبت می‌کند. `NotificationDispatcher` (مصرف‌کننده‌ی همان ماژول) برای هر کانال و مقصد یک ردیف `deliveries(notification_id, channel, target_hash, status sent|failed|skipped, attempts, unique(notification_id, channel, target_hash))` می‌سازد. مقصدی که `sent` است دوباره ارسال نمی‌شود. خطای گذرا exception می‌دهد و outbox دوباره تلاش می‌کند. توکن مرده حذف می‌شود و ردیفش `skipped` می‌شود.
- **نگهداری:** `NotificationRetentionJob` روزی یک بار اعلان‌های قدیمی‌تر از `RetentionDays` و deliveryهایشان را حذف می‌کند.

---

## پشته‌ی برانچ‌ها

| # | تسک | Jira | برانچ | روی |
|---|---|---|---|---|
| T1 | آماده‌سازی E9: سه ماژول، قراردادها، همه‌ی migrationها، درزهای Ordering/Catalog/Customers | KAN-13 | `feature/KAN-13-e9-groundwork` | `main` |
| T2 | B-43 کد تخفیف، کمپین، بنر | KAN-59 | `feature/KAN-59-promotions` | T1 |
| T3 | B-44 نظر غذا و فیلتر خودکار | KAN-60 | `feature/KAN-60-food-reviews` | T1 |
| T4 | B-45 اعلان درون‌اپ | KAN-61 | `feature/KAN-61-notifications-inbox` | T1 |
| T5 | B-46 پوش، Web Push، پیامک | KAN-62 | `feature/KAN-62-push-sms` | T4 |

T2، T3 و T4 جدا از هم روی T1 ساخته می‌شوند، چون T1 همه‌ی migrationها و سیم‌کشی مشترک (slnx، `Program.cs`، Dockerfile، `ApiStackFixture`) را انجام داده است. E10 هم‌زمان با E9 پیش می‌رود. اگر E10 زودتر مرج شد، T1 روی `main` تازه rebase می‌شود. مرج فقط با مالک انجام می‌شود. `AGENTS.md` ریشه هرگز commit نشود.

---

## Task 1: آماده‌سازی E9 (KAN-13)

**Files:**
- Create: `src/Modules/{Promotions,Reviews,Notifications}/**` با `dotnet new dokoon-module -n <Name>` و همان سیم‌کشی کامل E8/T1: slnx، `Program.cs`، Dockerfile (`efbundle-promotions|reviews|notifications`) + DockerTests، migration و outbox dispatcher در `ApiStackFixture`، اسکن معماری.
- Create: migrationهای `Promotions_Initial` (`promo_codes`، `promo_reservations`، `campaigns` + outbox/inbox)، `Reviews_Initial` (`food_reviews` با unique `(user_id, food_id)`، `food_review_stats`، `banned_terms` + outbox/inbox)، `Notifications_Initial` (`notifications` با index `(audience, recipient_id, created_at desc, id desc)` و unique `(source_event_id, kind)`، `deliveries`، `push_subscriptions` + outbox/inbox).
- Modify: `PersianText` را از `Catalog.Domain/Text/PersianText.cs` به `Dokoon.SharedKernel/Text/PersianText.cs` منتقل کن (Catalog از همان استفاده می‌کند). `NormalizeDigits(string)` و `FormatToman(long)` را اضافه کن. تست‌های موجود PersianText را هم منتقل کن.
- Modify (Ordering): `IPromotionPricing` را حذف کن. `CheckoutEvaluation` و `PlaceOrderCommand` مستقیم `IPromoEvaluator`/`IPromoReservations` را مصرف می‌کنند (بدنه در T2). `Order` + `PromoId?`، `PromoCode?` و `OrderPlacement` + همین دو. migration `Ordering_Promo`. پیاده‌سازی `ICustomerFoodHistory`، `IOrderNotificationInfo` و `ICustomerOrderHistory` در `Ordering.Infrastructure`.
- Modify (Catalog): `IHomeBanners.Current` ← `Task<IReadOnlyList<HomeBannerDto>> CurrentAsync(Guid? cityId, CancellationToken ct)`. `Food` + `Rating double`، `ReviewCount int`، `SetRating(double, int)`. migration `Catalog_FoodRating`. `FoodDto.Rating/Reviews` از این ستون‌ها نگاشت می‌شوند. اسکلت `ApplyFoodRating : IIntegrationEventConsumer<FoodRatingChanged>`.
- Modify (Customers.Contracts): `IPushDeviceDirectory` و `ICustomerNotificationPreferences` و `ICustomerNames` (Interfaces پایین) با پیاده‌سازی در Customers.Infrastructure.
- Modify (Identity.Contracts): `ITransactionalSms` با پیاده‌سازی روی provider فعلی (Kavenegar/sms.ir verify با چند token، Fake در Development) و همان `SmsDeliveryException` برای تلاش دوباره.
- Create: seed توسعه `deploy/db/seed/promotions-dev.json` (۳ کد: `WELCOME` percent ۲۰٪ سقف ۵۰۰۰۰ اولین سفارش، `FIX30` fixed ۳۰۰۰۰ حداقل ۱۵۰۰۰۰، `REST1` فقط رستوران seed؛ ۲ کمپین که یکی `ShowOnHome` دارد) و `deploy/db/seed/reviews-dev.json` (۳ عبارت ممنوع انگلیسی) + loader در `scripts/seed-dev.sh` + `tests/Dokoon.RepoTests/{PromotionsSeedTests,ReviewsSeedTests}.cs`.
- Modify: `.env.example` (سه کلید `CHANGE_ME`).
- Create: اسکلت همه‌ی انواع T2..T5 (بلوک‌های Interfaces).
- Test: `tests/Modules/Promotions/Dokoon.Modules.Promotions.Tests/PromotionsOptionsTests.cs`، `tests/Modules/Reviews/Dokoon.Modules.Reviews.Tests/ReviewsOptionsTests.cs`، `tests/Modules/Notifications/Dokoon.Modules.Notifications.Tests/{NotificationsOptionsTests,NotificationTemplatesTests}.cs`، `tests/Dokoon.SharedKernel.Tests/Text/PersianTextTests.cs`، `tests/Dokoon.Api.IntegrationTests/E9/E9ModulesBootTests.cs`، به‌روزرسانی تست‌های E6 که `IPromotionPricing` fake را داشتند (فقط نویسنده‌ی تست T1).

**Interfaces:**
- Produces (Promotions.Contracts):
```csharp
public sealed record PromoContext(Guid CustomerUserId, Guid RestaurantId, Guid CityId, long ItemsTotal, bool HasPriorOrder);
public sealed record PromoEvaluation(string Status, string? Reason, long Discount, Guid? PromoId); // Status: "none" | "ok" | "err"; Reason: section 1.1 codes
public interface IPromoEvaluator { Task<PromoEvaluation> EvaluateAsync(string? code, PromoContext context, CancellationToken ct); }
public interface IPromoReservations { Task<Result<PromoEvaluation>> ReserveAsync(string code, Guid orderId, PromoContext context, CancellationToken ct); } // failure: PromoErrors.NotReservable (PROMO_NOT_RESERVABLE, Conflict)
public sealed record CampaignBanner(Guid Id, string Title, string Text, string ImageUrl, IReadOnlyList<Guid> RestaurantIds);
public interface ICampaignBanners { Task<IReadOnlyList<CampaignBanner>> ForHomeAsync(Guid? cityId, CancellationToken ct); }
public sealed record RestaurantHighlight(Guid RestaurantId, string? BadgeText, string? BadgeTone, string? Offer);
public interface IRestaurantHighlights { Task<IReadOnlyDictionary<Guid, RestaurantHighlight>> ForAsync(IReadOnlyCollection<Guid> restaurantIds, Guid? cityId, CancellationToken ct); }
```
- Produces (Reviews.Contracts): `public sealed record FoodRatingChanged(Guid EventId, DateTimeOffset OccurredAt, Guid FoodId, double Average, int Count) : IDomainEvent;`
- Produces (Notifications.Contracts): `public static class NotificationKinds { /* the 12 constants of section 1.4 */ public static readonly IReadOnlyList<string> All; }`
- Produces (Ordering.Contracts):
```csharp
public interface ICustomerOrderHistory { Task<bool> HasPriorOrderAsync(Guid customerUserId, CancellationToken ct); } // section 1.1 statuses
public interface ICustomerFoodHistory { Task<DateTimeOffset?> LastDeliveredWithFoodAsync(Guid customerUserId, Guid foodId, CancellationToken ct); } // order_lines.food_id join
public sealed record OrderNotificationInfo(Guid OrderId, string Number, Guid CustomerUserId, Guid RestaurantId, string RestaurantName, string Fulfillment, string PaymentStatus, bool WasPlaced);
public interface IOrderNotificationInfo { Task<OrderNotificationInfo?> GetAsync(Guid orderId, CancellationToken ct); } // WasPlaced: ever reached PLACED
```
- Produces (Customers.Contracts):
```csharp
public sealed record PushTarget(string Channel, string TokenHash, string Token); // Channel: "fcm" | "webpush" | "other"; Token decrypted, never logged
public interface IPushDeviceDirectory { Task<IReadOnlyList<PushTarget>> ForUserAsync(Guid userId, CancellationToken ct); Task RemoveAsync(string tokenHash, CancellationToken ct); }
public interface ICustomerNotificationPreferences { Task<bool> OrdersEnabledAsync(Guid userId, CancellationToken ct); } // no settings row => true (CustomerSettings.Default)
public interface ICustomerNames { Task<string> ReviewerNameAsync(Guid userId, CancellationToken ct); } // first word of Name, or ""
```
- Produces (Identity.Contracts): `public interface ITransactionalSms { Task SendAsync(string phone, string templateId, IReadOnlyList<string> tokens, CancellationToken ct); }` (پیامک ناموفق ← `SmsDeliveryException`).
- Produces (Notifications.Infrastructure): `public sealed record NotificationTemplate(string Kind, string Title, string Body); public interface INotificationTemplates { NotificationTemplate Get(string kind); string Render(string text, IReadOnlyDictionary<string, string> values); }`. بارگذاری از embedded JSON؛ اگر قالب یکی از `NotificationKinds.All` نباشد، شروع برنامه شکست می‌خورد. `{name}` ناشناس در Render دست‌نخورده می‌ماند.

- [ ] **Step 1: تست‌های قرمز**
  - `PersianTextTests`: `NormalizeDigits("۰۹۱۲")` == `"0912"`؛ ارقام عربی `٠..٩` هم تبدیل می‌شوند؛ `FormatToman(1250000)` == `"۱٬۲۵۰٬۰۰۰"`؛ همه‌ی تست‌های قبلی `Normalize` بعد از جابه‌جایی سبز می‌مانند.
  - `*OptionsTests`: هر کلید جدول Global Constraints بیرون از بازه ← شروع شکست می‌خورد؛ `Fcm:ProjectId` خالی ← معتبر (FCM غیرفعال).
  - `NotificationTemplatesTests`: برای هر `NotificationKinds.All` عنوان و متن غیرخالی هست؛ `Render("#{number}", {number: "9001"})` == `"#9001"`؛ هیچ قالبی کلید `{...}` بیرون از `number|restaurant|amount` ندارد.
  - `E9ModulesBootTests`: API با سه ماژول بالا می‌آید، سه schema و جدول‌های بخش Files وجود دارند و `GET /v1/foods/{seedFoodId}` `rating == 0` و `reviews == 0` برمی‌گرداند.
  - `PromotionsSeedTests`/`ReviewsSeedTests`: JSON معتبر است، کدها با الگوی `^[A-Z0-9-]{3,20}$` می‌خوانند و هیچ حرف فارسی ندارد.
- [ ] **Step 2:** build سبز، تست‌های T1 قرمز. **Step 3:** پیاده‌سازی (سیم‌کشی، migration، انتقال PersianText، پیاده‌سازی قراردادهای Ordering/Customers/Identity). **Step 4:** `bash scripts/pre-pr.sh --image` سبز. **Step 5:** commit `feat(e9): scaffold promotions, reviews and notifications modules (KAN-13)`.

---

## Task 2: B-43 کد تخفیف، کمپین، بنر (KAN-59)

**Files:**
- Create: `Promotions.Domain/{Promos/PromoCode.cs,Promos/PromoReservation.cs,Campaigns/Campaign.cs,PromoErrors.cs}`، `Promotions.Application/{Promos/ListPromosQuery.cs,Campaigns/{ListCampaignsQuery,GetCampaignQuery}.cs}`، `Promotions.Infrastructure/{PromoEvaluator,PromoReservations,FailedLookupCounter,CampaignBanners,RestaurantHighlights,ReservationReleaseConsumers,ReservationSweeper}.cs`، `Promotions.Endpoints/{PromoEndpoints,CampaignEndpoints}.cs`، `perf/k6/promotions/{promos,campaigns,quote-with-promo}.js`.
- Modify: `Ordering.Application/Checkout/CheckoutEvaluation.cs`، `Ordering.Application/.../PlaceOrderCommand.cs`، `Catalog.Infrastructure` (پیاده‌سازی `IHomeBanners` با `ICampaignBanners`؛ پرکردن `badge`/`offer` کارت‌ها با `IRestaurantHighlights` در همه‌ی queryهای کارت).
- Test: `tests/Modules/Promotions/Dokoon.Modules.Promotions.Tests/{PromoCodeTests,CampaignTests}.cs`، `tests/Dokoon.Api.IntegrationTests/Promotions/{QuotePromoTests,PlaceOrderPromoTests,PromoReservationConcurrencyTests,PromoReleaseTests,PromoEndpointsTests,CampaignEndpointsTests,HomeBannersTests}.cs`.

**Interfaces:**
- Consumes: T1 (Promotions.Contracts، `ICustomerOrderHistory`، `IOrderPaymentView`).
- Produces:
```csharp
public sealed class PromoCode : AggregateRoot<Guid>
{
    public static string NormalizeInput(string raw);                       // trim, NormalizeDigits, ToUpperInvariant
    public Result<long> Evaluate(PromoContext context, int activeTotal, int activeForUser, DateTimeOffset now); // failure Error.Code = section 1.1 reason
    public long DiscountFor(long itemsTotal);
}
public sealed record PromoDto(string Code, string Title, string Sub, string Badge, DateTimeOffset ExpiresAt);
public sealed record ListPromosQuery(Guid UserId, Guid? CityId) : IQuery<Result<IReadOnlyList<PromoDto>>>;
public sealed record CampaignDto(Guid Id, string Title, string Text, string ImageUrl, IReadOnlyList<Guid> RestaurantIds);
public sealed record ListCampaignsQuery(Guid? CityId) : IQuery<Result<IReadOnlyList<CampaignDto>>>;
public sealed record GetCampaignQuery(Guid Id) : IQuery<Result<CampaignDto>>;
```

**قواعد:**
1. **quote:** `CheckoutEvaluation` برای کد غیرخالی `IPromoEvaluator.EvaluateAsync` را با `HasPriorOrder` از `ICustomerOrderHistory` صدا می‌زند. `ok` ← `discount` و `total` کم می‌شوند و `promo = {status: ok}`. `err` ← `promo = {status: err, message: Reason}` و مبلغ بی‌تغییر. کد خالی ← `none`. quote هرگز به‌خاطر کد خطا نمی‌دهد.
2. **ثبت سفارش:** پس از همه‌ی بررسی‌ها و قبل از ذخیره، کدی که در quote `ok` بود `IPromoReservations.ReserveAsync(code, order.Id, ctx)` می‌شود. موفق ← `Order.PromoId/PromoCode/Discount`. ناموفق ← ۴۰۹ `PRICE_CHANGED`. کد `err` ← سفارش بدون تخفیف ثبت می‌شود. Id سفارش پیش از رزرو ساخته می‌شود (`Ids.New()`)، پس رزرو و سفارش یک `order_id` دارند. اگر ذخیره‌ی سفارش بعد از رزرو شکست بخورد، `ReservationSweeper` رزرو را آزاد می‌کند.
3. **شمارش حدس نامعتبر:** `FailedLookupCounter` روی Redis با کلید `promo:fail:{userId}` و TTL پنجره کار می‌کند. فقط `PROMO_INVALID` (کد ناموجود) شمرده می‌شود.
4. **`GET /v1/promos`** (`Policies.Customer`، rate-limit `promo`): کدهای `public` و فعال (`StartsAt ≤ now < EndsAt`) که شهر و سقف کل‌شان مجاز است و کاربر سهمیه‌اش را تمام نکرده، به ترتیب `EndsAt` صعودی. `expiresAt = EndsAt`. کد `FirstOrderOnly` برای کاربری که سفارش قبلی دارد نشان داده نمی‌شود. `cityId` اختیاری از query است.
5. **`GET /v1/campaigns`** و **`GET /v1/campaigns/{id}`** (`AllowAnonymous`، rate-limit `public`): بخش ۱.۲.
6. **بنر و نشان:** `/home.banners` = `ICampaignBanners.ForHomeAsync`. همه‌ی کارت‌های رستوران (home، `/restaurants`، search، favorites) با **یک** فراخوانی batch از `IRestaurantHighlights` پر می‌شوند (بدون N+1). `badge = {text, tone}` یا null و `offer` یا null.

- [ ] **Step 1: تست‌های قرمز**
  - `PromoCodeTests`: percent ۲۰٪ روی ۳۰۰۰۰۰ با سقف ۵۰۰۰۰ ← ۵۰۰۰۰؛ fixed ۳۰۰۰۰ روی ۲۰۰۰۰ ← ۲۰۰۰۰؛ ترتیب دلیل‌ها (کد منقضی و خارج از رستوران ← `PROMO_EXPIRED`)؛ `activeForUser == PerUserLimit` ← `PROMO_USER_LIMIT`؛ `NormalizeInput(" w۱ ")` == `"W1"`.
  - `QuotePromoTests`: `WELCOME` برای مشتری بی‌سفارش ← `promo.status == "ok"` و `discount == min(floor(itemsTotal*0.2), 50000)` و `total == itemsTotal + deliveryFee - discount`؛ همان کد برای مشتری با سفارش `DELIVERED` ← `err` و `PROMO_FIRST_ORDER_ONLY` و `discount == 0`؛ کد ناموجود ← `err` و `PROMO_INVALID` و ۲۰۰؛ کد `REST1` در رستوران دیگر ← `PROMO_NOT_APPLICABLE`؛ ۱۱ کد ناموجود پیاپی و سپس `WELCOME` معتبر ← `PROMO_INVALID`.
  - `PlaceOrderPromoTests`: سفارش نقدی با `FIX30` ← `order.discount == 30000` و یک رزرو `reserved`؛ سفارش با کد `err` ← ۲۰۱ با `discount == 0`؛ سفارش آنلاین با کد ← تخفیف در مبلغ پرداخت (`AmountToman == total`).
  - `PromoReservationConcurrencyTests`: ۵ ثبت سفارش هم‌زمان یک مشتری با کد `PerUserLimit = 1` ← دقیقاً یک ۲۰۱ با تخفیف و بقیه ۴۰۹ `PRICE_CHANGED`؛ کد با `TotalLimit = 3` و ۱۰ مشتری هم‌زمان ← دقیقاً ۳ رزرو.
  - `PromoReleaseTests`: سفارش تخفیف‌دار رد شد / مشتری لغو کرد / منقضی شد / `PAYMENT_FAILED` شد ← رزرو `released` و کد دوباره در quote `ok` است؛ رویداد تکراری ← بدون خطا؛ رزرو بدون سفارش که از `ReservationSweepMinutes` گذشته (با `FakeTimeProvider`) ← `released`.
  - `PromoEndpointsTests`: بدون توکن ← ۴۰۱؛ فقط کدهای `public` و فعال؛ کد مصرف‌شده‌ی کاربر نشان داده نمی‌شود؛ شکل پاسخ با schema `Promo` قرارداد می‌خواند.
  - `CampaignEndpointsTests`: مهمان ← ۲۰۰؛ کمپین منقضی نیست؛ `/campaigns/{منقضی}` ← ۴۰۴؛ شکل `Campaign`.
  - `HomeBannersTests`: `/home` فقط کمپین `ShowOnHome` را در `banners` دارد؛ کارت رستوران `REST1` `offer == "<title seed>"` دارد و کارت رستوران کمپین `badge.tone` دارد؛ شمارش کوئری‌های Promotions برای یک صفحه‌ی ۲۰ کارتی ≤ ۲.
- [ ] **Step 2:** قرمز. **Step 3:** پیاده‌سازی. **Step 4:** pre-pr سبز. **Step 5:** commit `feat(promotions): apply promo codes in quote and order with atomic reservation (KAN-59)`.

---

**تصمیم‌های اجرایی T2 (2026-12-17):**
- قرارداد پین‌شدهٔ `OrderDraft` شناسهٔ quote یا مبلغ تخفیف مورد انتظار ندارد. برای حفظ قرارداد، آخرین تخفیف تأییدشده برای هر مشتری، رستوران و کد نرمال‌شده به مدت ۳۰ دقیقه در Redis نگه داشته می‌شود. تغییر آن باعث `PRICE_CHANGED` می‌شود. quote تازه‌ای که همان کد را با `err` برگرداند سابقهٔ تخفیف را پاک می‌کند تا سفارش بدون تخفیف قابل ثبت باشد.
- در آزمون هم‌زمانی ابتدا یک quote معتبر گرفته می‌شود. اگر مشتری هیچ quote معتبری برای آن کد نداشته باشد و هنگام ارزیابی ثبت سفارش کد نامعتبر باشد، همان قاعدهٔ B-43 برای سفارش بدون تخفیف اعمال می‌شود.
- مبلغی که پس از گرفتن قفل رزرو به دست می‌آید با مبلغ ارزیابی ثبت سفارش تطبیق داده می‌شود. اگر تخفیف تغییر کرده باشد، رزرو تازه ساخته نمی‌شود.
- ساختار جدول‌ها و دادهٔ توسعه در T1 اضافه شده‌اند و T2 از همان migration استفاده می‌کند.

## Task 3: B-44 نظر غذا و فیلتر خودکار (KAN-60)

**Files:**
- Create: `Reviews.Domain/{FoodReview.cs,FoodReviewStats.cs,ReviewTextNormalizer.cs,ReviewTextFilter.cs,ReviewErrors.cs}`، `Reviews.Application/{SubmitReviewCommand,GetFoodReviewsQuery,ReviewCursor}.cs`، `Reviews.Application/Abstractions/{IReviewEligibility,IBannedTerms,IFoodLookup}.cs`، `Reviews.Infrastructure/{DeliveredOrderEligibility,BannedTermsCache,FoodLookup}.cs`، `Reviews.Endpoints/FoodReviewEndpoints.cs`، `Catalog.Infrastructure/Persistence/ApplyFoodRating.cs` (بدنه)، `perf/k6/reviews/{list,submit}.js`.
- Modify: `Catalog.Contracts/IRestaurantCatalog.cs` + `Task<FoodReviewTarget?> FoodForReviewAsync(Guid foodId, CancellationToken ct)` با `public sealed record FoodReviewTarget(Guid FoodId, Guid RestaurantId);` (غذای حذف‌شده یا رستوران پنهان ← null).
- Test: `tests/Modules/Reviews/Dokoon.Modules.Reviews.Tests/{ReviewTextFilterTests,FoodReviewTests,FoodReviewStatsTests}.cs`، `tests/Dokoon.Api.IntegrationTests/Reviews/{SubmitReviewTests,FoodReviewsPageTests,FoodRatingProjectionTests}.cs`.

**Interfaces:**
- Consumes: T1 (`ICustomerFoodHistory`، `ICustomerNames`، `FoodRatingChanged`، `PersianText`).
- Produces:
```csharp
public static class ReviewTextNormalizer { public static string Normalize(string text); }       // section 1.3
public sealed record ReviewFlags(bool BannedTerm, bool Phone, bool Link) { public bool Any => BannedTerm || Phone || Link; }
public static class ReviewTextFilter { public static ReviewFlags Inspect(string? text, IReadOnlyCollection<string> normalizedBannedTerms); }
public sealed class FoodReview : AggregateRoot<Guid>
{
    public static FoodReview Submit(Guid foodId, Guid restaurantId, Guid userId, string authorName, int stars, string? text, ReviewFlags flags, bool autoApprove, DateTimeOffset now);
    public ReviewStatus Status { get; }  // enum ReviewStatus { Pending, Approved, Rejected, Removed }
}
public sealed class FoodReviewStats { public void Apply(int stars, int delta); public double Average { get; } public int Count { get; } public IReadOnlyList<int> Distribution { get; } } // Distribution = [s5..s1]
public interface IReviewEligibility { Task<Result> CheckAsync(Guid userId, Guid foodId, CancellationToken ct); } // failure REVIEW_NOT_ALLOWED (Forbidden)
public sealed record SubmitReviewCommand(Guid UserId, Guid FoodId, int Stars, string? Text) : ICommand<Result>;
public sealed record ReviewDto(Guid Id, string UserName, int Stars, string Text, DateTimeOffset CreatedAt);
public sealed record ReviewPageDto(double Average, int Count, IReadOnlyList<int> Distribution, IReadOnlyList<ReviewDto> Items, string? NextCursor);
public sealed record GetFoodReviewsQuery(Guid FoodId, string? Cursor) : IQuery<Result<ReviewPageDto>>;
```

**قواعد:**
1. **`POST /v1/foods/{id}/reviews`** (`Policies.Customer`، rate-limit `review`، `.AcceptIdempotencyKey()`): validator: `Stars` ۱..۵ و `Text` ≤۵۰۰ (پس از trim؛ رشته‌ی خالی یعنی null). غذا ناپیدا ← ۴۰۴؛ صلاحیت ← ۴۰۳ `REVIEW_NOT_ALLOWED`؛ تکراری ← ۴۰۹ `ALREADY_REVIEWED` (unique index، و `DbUpdateException` تکراری هم به همین کد نگاشت می‌شود)؛ ← ۲۰۱ بی‌بدنه. پاسخ وضعیت بررسی را لو نمی‌دهد.
2. **آمار و رویداد:** نظر `Approved` در همان تراکنش `food_review_stats` را با `SELECT ... FOR UPDATE` یا upsert اتمیک به‌روز می‌کند و `FoodRatingChanged` را در outbox می‌گذارد. نظر `Pending` آمار را تغییر نمی‌دهد. متد دامنه‌ی `Approve/Reject/Remove` (برای E11) هم فقط با همین مسیر آمار را تغییر می‌دهد. پیاده‌سازی endpoint آن‌ها در E11 است.
3. **`GET /v1/foods/{id}/reviews`** (`AllowAnonymous`، rate-limit `public`): بخش ۱.۳. cursor نامعتبر ← ۴۰۰ `VALIDATION_FAILED` (همان کد اعتبارسنجی موجود). `text` نظر بی‌متن `""` است.
4. **`BannedTermsCache`:** عبارت‌ها را نرمال‌شده ۵ دقیقه در حافظه نگه می‌دارد (E11 پس از تغییر cache را با رویداد خالی می‌کند؛ این‌جا فقط TTL).
5. لاگ ثبت نظر فقط `foodId`، `stars` و flagها را دارد، نه متن.

- [ ] **Step 1: تست‌های قرمز**
  - `ReviewTextFilterTests` (ورودی فارسی فقط با escape): `"۰۹۱۲ ۳۴۵ ۶۷۸۹"` ← `Phone`؛ `"0912-345-6789"` ← `Phone`؛ `"+98 912 345 6789"` ← `Phone`؛ `"t . me/abc"` ← `Link`؛ `"www٫site٫ir"` ← `Link`؛ `"@dokoon_off"` ← `Link`؛ عبارت ممنوع با نیم‌فاصله‌ی `‌` وسطش ← `BannedTerm`؛ `"5 stars, 2 people"` ← هیچ flag؛ `"ک"` و `"ك"` (ک فارسی و عربی) یکسان نرمال می‌شوند.
  - `FoodReviewTests`: flag ← `Pending` حتی با `autoApprove`؛ بی‌flag و `autoApprove` ← `Approved`؛ بی‌flag و `!autoApprove` ← `Pending`.
  - `FoodReviewStatsTests`: ستاره‌های ۵،۴،۴ ← `Average == 4.3`، `Distribution == [1,2,0,0,0]`؛ `Apply(4, -1)` ← آمار برمی‌گردد.
  - `SubmitReviewTests`: مشتری با سفارش تحویل‌شده‌ی آن غذا ← ۲۰۱ و `GET /foods/{id}` `reviews == 1`؛ بی‌سفارش ← ۴۰۳ `REVIEW_NOT_ALLOWED`؛ تحویل ۳۱ روز پیش (`FakeTimeProvider`) ← ۴۰۳؛ دوم ← ۴۰۹ `ALREADY_REVIEWED`؛ دو POST هم‌زمان ← یک ۲۰۱ و یک ۴۰۹؛ `stars = 6` ← ۴۰۰؛ متن ۵۰۱ نویسه ← ۴۰۰؛ متن دارای شماره ← ۲۰۱ ولی در GET دیده نمی‌شود و `count` تغییر نمی‌کند؛ بی‌توکن ← ۴۰۱؛ لاگ‌ها (`FakeLogCollector`) متن نظر را ندارند.
  - `FoodReviewsPageTests`: ۲۵ نظر تأییدشده ← صفحه‌ی اول ۲۰ مورد با `nextCursor`، صفحه‌ی دوم ۵ مورد با `nextCursor == null`، ترتیب نزولی؛ نظر `Pending` نیست؛ مهمان ← ۲۰۰؛ شکل پاسخ با `ReviewPage` قرارداد می‌خواند؛ `userName` اولین کلمه‌ی نام پروفایل است.
  - `FoodRatingProjectionTests`: پس از ثبت دو نظر ۵ و ۳ ← `GET /foods/{id}` در ≤۵ ثانیه `rating == 4.0` و `reviews == 2` و همین در `/restaurants/{id}/menu`؛ رویداد تکراری ← بدون تغییر.
- [ ] **Step 2:** قرمز. **Step 3:** پیاده‌سازی. **Step 4:** pre-pr سبز. **Step 5:** commit `feat(reviews): add food reviews with automatic text filter (KAN-60)`.

---

**تصمیم‌های اجرایی T3 (2026-12-17):**
- نگاشت سراسری برای خطای اعتبارسنجی ۴۲۲ است. طبق قاعدهٔ T3، فقط مسیرهای ثبت و فهرست نظر، کد `VALIDATION_FAILED` را با وضعیت ۴۰۰ می‌فرستند.
- نرمال‌ساز مشترک جست‌وجو نیم‌فاصله را به فاصله تبدیل می‌کند. فیلتر نظر طبق بخش ۱.۳ آن را پیش از فراخوانی نرمال‌ساز مشترک حذف می‌کند.
- با چند dispatcher امکان رسیدن رویدادهای آمار خارج از ترتیب وجود دارد. هر تغییر آمار یک revision افزایشی می‌گیرد تا کاتالوگ نسخهٔ قدیمی را روی آمار جدید ننویسد.

## Task 4: B-45 اعلان درون‌اپ (KAN-61)

**Files:**
- Create: `Notifications.Domain/{Notification.cs,NotificationErrors.cs}`، `Notifications.Application/{ListNotificationsQuery,MarkNotificationsReadCommand,ListRestaurantNotificationsQuery,MarkRestaurantNotificationsReadCommand,NotificationCursor}.cs`، `Notifications.Infrastructure/{NotificationFactory,OrderNotificationConsumers,PaymentNotificationConsumers,CourierDocumentNotificationConsumer,NotificationRetentionJob,NotificationTemplates}.cs`، `Notifications.Infrastructure/Templates/notification-templates.json`، `Notifications.Endpoints/{CustomerNotificationEndpoints,RestaurantNotificationEndpoints}.cs`، `perf/k6/notifications/{list,read}.js`.
- Test: `tests/Modules/Notifications/Dokoon.Modules.Notifications.Tests/{NotificationTests,NotificationFactoryTests}.cs`، `tests/Dokoon.Api.IntegrationTests/Notifications/{OrderNotificationTests,CustomerNotificationEndpointTests,RestaurantNotificationEndpointTests,NotificationRetentionTests}.cs`.

**Interfaces:**
- Consumes: T1 (`IOrderNotificationInfo`، `NotificationKinds`، `INotificationTemplates`، رویدادهای Ordering/Payments/Onboarding).
- Produces:
```csharp
public sealed class Notification : AggregateRoot<Guid>
{
    public static Notification Create(string audience, Guid recipientId, string kind, string title, string body, string? targetScreen, Guid? targetId, Guid sourceEventId, DateTimeOffset now); // raises NotificationCreated
    public void MarkRead(DateTimeOffset now); // idempotent
}
public sealed record NotificationCreated(Guid EventId, DateTimeOffset OccurredAt, Guid NotificationId) : IDomainEvent; // internal to the module (Notifications.Domain)
public interface INotificationFactory { Task CreateAsync(string kind, string audience, Guid recipientId, IReadOnlyDictionary<string, string> values, string? targetScreen, Guid? targetId, Guid sourceEventId, CancellationToken ct); } // duplicate (sourceEventId, kind) => no-op
public sealed record NotificationDto(Guid Id, string Title, string Body, bool Read, DateTimeOffset CreatedAt, NotificationTargetDto? Target);
public sealed record NotificationTargetDto(string Screen, Guid? Id);
public sealed record NotificationPageDto(IReadOnlyList<NotificationDto> Items, string? NextCursor);
public sealed record ListNotificationsQuery(Guid UserId, string? Cursor) : IQuery<Result<NotificationPageDto>>;
public sealed record MarkNotificationsReadCommand(Guid UserId, IReadOnlyList<Guid>? Ids, bool All) : ICommand<Result>;
public sealed record RestaurantNotificationDto(Guid Id, string Title, string Text, DateTimeOffset CreatedAt, bool Unread);
public sealed record ListRestaurantNotificationsQuery(Guid RestaurantId) : IQuery<Result<IReadOnlyList<RestaurantNotificationDto>>>;
public sealed record MarkRestaurantNotificationsReadCommand(Guid RestaurantId, IReadOnlyList<Guid>? Ids) : ICommand<Result>; // null = all
```

**قواعد:**
1. **مصرف‌کننده‌ها** (هر کدام با `InboxGuard<NotificationsDbContext>`): جدول بخش ۱.۴. `IOrderNotificationInfo.GetAsync` شماره و نام رستوران را می‌دهد. سفارش ناپیدا ← هیچ اعلانی ساخته نمی‌شود و لاگ هشدار بدون PII ثبت می‌شود. `OrderExpired`: اگر `WasPlaced == false` (پرداخت آنلاین کامل نشد) هیچ اعلانی برای هیچ طرف ساخته نمی‌شود.
2. **`GET /v1/notifications`** (`Policies.Customer`، rate-limit `general`): اعلان‌های `customer` همان کاربر، `CreatedAt` و `Id` نزولی، ۲۰ مورد در هر صفحه، با cursor. `target = {screen, id}` یا null.
3. **`POST /v1/notifications/read`**: validator: یا `all == true` یا `ids` ۱..۱۰۰ عضو (هر دو خالی ← ۴۰۰). idهای غیرخودی بی‌صدا نادیده گرفته می‌شوند (deny-by-default: فقط `WHERE recipient_id = @user`). ← ۲۰۴. یک `UPDATE` گروهی.
4. **`GET /v1/r/notifications`** (همان policy دیگر endpointهای `/r`، رستوران از توکن): ۵۰ اعلان آخر رستوران، نزولی. **`POST /v1/r/notifications/read`**: `ids` حذف‌شده ← همه؛ ≤۱۰۰ عضو ← ۲۰۴.
5. **`NotificationRetentionJob`**: الگوی `AcceptDeadlineExpirer` با `PeriodicTimer` و `TimeProvider`، روزی یک بار، حذف دسته‌ای ۱۰۰۰ تایی.
6. این تسک فقط ذخیره می‌کند. `NotificationCreated` در outbox ثبت می‌شود، ولی `NotificationDispatcher` در T5 است (در T4 مصرف‌کننده‌ای ندارد و outbox آن را پردازش‌شده علامت می‌زند).

- [ ] **Step 1: تست‌های قرمز**
  - `NotificationFactoryTests`: `order_accepted` با `{number: "9001", restaurant: "R"}` ← عنوان شامل `"9001"` و متن شامل `"R"`؛ نوع ناشناس ← `ArgumentException`.
  - `OrderNotificationTests`: پذیرش سفارش ← یک اعلان `order_accepted` برای مشتری با `target.screen == "order"` و `target.id == orderId` در ≤۵ ثانیه؛ ثبت سفارش نقدی ← `restaurant_new_order` برای رستوران؛ لغو مشتری ← `restaurant_order_canceled`؛ رد ← `order_rejected`؛ `READY` با تحویل پیک ← هیچ اعلان مشتری؛ `READY` با `pickup` ← `order_ready_pickup`؛ سفارش آنلاین که پرداختش منقضی شد ← هیچ اعلانی؛ `PaymentRefunded` ← `payment_refunded` با مبلغ ارقام فارسی؛ رویداد تکراری ← یک اعلان؛ `CourierDocumentExpiring` ← یک ردیف `courier`.
  - `CustomerNotificationEndpointTests`: ۲۵ اعلان ← دو صفحه؛ اعلان کاربر دیگر دیده نمی‌شود؛ `read {ids:[mine, other]}` ← فقط مال خودش خوانده می‌شود؛ `read {all: true}` ← همه `read == true`؛ بدنه‌ی `{}` ← ۴۰۰؛ ۱۰۱ id ← ۴۰۰؛ بی‌توکن ← ۴۰۱؛ شکل با `NotificationPage` قرارداد می‌خواند.
  - `RestaurantNotificationEndpointTests`: مدیر رستوران A اعلان B را نمی‌بیند و نمی‌تواند بخواند؛ `read {}` ← همه `unread == false`؛ شکل با `Notification` قرارداد رستوران می‌خواند؛ توکن مشتری ← ۴۰۳.
  - `NotificationRetentionTests`: اعلان ۹۱ روزه حذف می‌شود و ۸۹ روزه می‌ماند (`FakeTimeProvider`).
- [ ] **Step 2:** قرمز. **Step 3:** پیاده‌سازی. **Step 4:** pre-pr سبز. **Step 5:** commit `feat(notifications): store order notifications with customer and restaurant inbox (KAN-61)`.

---

## Task 5: B-46 پوش، Web Push، پیامک (KAN-62)

**Files:**
- Create: `Notifications.Application/Abstractions/{IPushSender,ISmsNotifier}.cs`، `Notifications.Application/PushSubscriptions/SubscribeRestaurantPushCommand.cs`، `Notifications.Domain/{Delivery.cs,PushSubscription.cs}`، `Notifications.Infrastructure/{NotificationDispatcher,RestaurantRealtimeNotifier,PushTargetsResolver,SmsNotifier}.cs`، `Notifications.Infrastructure/Push/{FcmPushSender,FcmAccessTokenProvider,WebPushSender,WebPushCrypto,VapidSigner,NullPushSender}.cs`، `Notifications.Endpoints/RestaurantPushEndpoints.cs`، `perf/k6/notifications/subscribe.js`.
- Modify: `Directory.Packages.props` (`Google.Apis.Auth`؛ مجوز Apache-2.0 را بررسی و در PR ذکر کن).
- Test: `tests/Modules/Notifications/Dokoon.Modules.Notifications.Tests/{WebPushCryptoTests,VapidSignerTests,FcmPushSenderTests,WebPushSenderTests}.cs`، `tests/Dokoon.Api.IntegrationTests/Notifications/{NotificationDispatchTests,NotificationDispatchIdempotencyTests,RestaurantPushSubscribeTests,RestaurantNotificationRealtimeTests}.cs`.

**Interfaces:**
- Consumes: T1 (`IPushDeviceDirectory`، `ICustomerNotificationPreferences`، `ITransactionalSms`، `IUserDirectory.PhoneOfAsync`، `IRealtimeBus`)، T4 (`Notification`، `NotificationCreated`).
- Produces:
```csharp
public sealed record PushMessage(string Title, string Body, string? TargetScreen, Guid? TargetId, Guid NotificationId);
public enum PushOutcome { Sent, TokenGone, TransientFailure }
public interface IPushSender { string Channel { get; } bool Enabled { get; } Task<PushOutcome> SendAsync(string token, PushMessage message, CancellationToken ct); } // Channel: "fcm" | "webpush" | "other"
public sealed class PushSubscription : AggregateRoot<Guid> // restaurant subscriptions; token protected + hashed like Customers.PushDevice
{
    public static PushSubscription Register(Guid restaurantId, Guid managerUserId, string channel, string tokenHash, string protectedToken, DateTimeOffset now);
}
public sealed record SubscribeRestaurantPushCommand(Guid RestaurantId, Guid ManagerUserId, string Provider, string Token) : ICommand<Result>; // ToString() hides Token
public static class WebPushCrypto { public static byte[] Encrypt(ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> uaPublicKey, ReadOnlySpan<byte> authSecret, ECDiffieHellman asKeys, ReadOnlySpan<byte> salt); } // RFC 8291 aes128gcm
public sealed class VapidSigner { public string AuthorizationHeader(Uri endpoint, DateTimeOffset now); } // "vapid t=<ES256 JWT>, k=<public key>", exp = now + 12h
```

**قواعد:**
1. **`NotificationDispatcher : IIntegrationEventConsumer<NotificationCreated>`:** کانال‌ها را از جدول بخش ۱.۴ تعیین می‌کند. برای هر مقصد: اگر delivery آن `sent` یا `skipped` است رد می‌شود؛ وگرنه ارسال می‌کند و ردیف را ذخیره می‌کند (هر مقصد `SaveChanges` خودش را دارد). `TokenGone` ← حذف توکن (`IPushDeviceDirectory.RemoveAsync` یا حذف `PushSubscription`) و `skipped`. `TransientFailure` ← `failed` و در پایان exception تا outbox دوباره تلاش کند (مقصدهای `sent` تکرار نمی‌شوند). پس از ۵ تلاش outbox، مقصد `failed` می‌ماند و یک لاگ هشدار بدون PII ثبت می‌شود.
2. **بلادرنگ رستوران:** قاب `notification.created` (بخش ۱.۴) با target_hash ثابت `realtime`، پیش از پوش.
3. **پوش مشتری:** `OrdersEnabledAsync == false` ← کانال پوش `skipped`. دستگاه‌ها از `IPushDeviceDirectory.ForUserAsync` می‌آیند. `channel = other` ← `NullPushSender` (`Enabled = false`) که `skipped` ثبت می‌کند.
4. **FCM** (HTTP v1): `POST {BaseUrl}/v1/projects/{ProjectId}/messages:send` با `Authorization: Bearer <token>`. توکن را `FcmAccessTokenProvider` از سرویس‌اکانت env با scope `https://www.googleapis.com/auth/firebase.messaging` می‌گیرد و تا ۵ دقیقه پیش از انقضا cache می‌کند. بدنه: `{message: {token, notification: {title, body}, data: {notificationId, screen, id}, android: {priority: "high"}}}`. پاسخ ۴۰۴ یا `UNREGISTERED`/`INVALID_ARGUMENT` روی token ← `TokenGone`؛ ۴۲۹/۵xx/timeout (۱۰ ثانیه) ← `TransientFailure`.
5. **Web Push:** token مشتری یا رستوران JSON اشتراک مرورگر است: `{endpoint, keys: {p256dh, auth}}`. endpoint باید `https` باشد و میزبانش در allow-list `Notifications:WebPush:AllowedHosts` (پیش‌فرض: `fcm.googleapis.com`، `updates.push.services.mozilla.com`، `*.notify.windows.com`، `web.push.apple.com`) قرار بگیرد، وگرنه subscribe ← ۴۰۰ (جلوی SSRF را می‌گیرد). payload JSON همان `PushMessage` است با `Content-Encoding: aes128gcm`، `TTL: 86400` و `Urgency: high` برای `restaurant_new_order`. ۴۰۴/۴۱۰ ← `TokenGone`.
6. **پیامک:** فقط برای نوع‌هایی که `Notifications:Sms:Templates:<kind>` دارند. تلفن مشتری و پیک از `IUserDirectory.PhoneOfAsync` می‌آید. token‌های قالب به ترتیب `[number]` یا برای `payment_refunded` `[number, amount]` و برای پیک `[]` هستند. `SmsDeliveryException` ← `TransientFailure`.
7. **`POST /v1/r/push/subscribe`** (policy `/r`، rate-limit `register-device`): `provider ∈ {webpush, fcm}` (دیگر ← ۴۰۰)؛ `token` ≤۴۰۹۶ و برای `webpush` JSON معتبر طبق قاعده‌ی ۵. upsert روی hash؛ بیش از `MaxPushSubscriptionsPerRestaurant` ← قدیمی‌ترین حذف می‌شود. ← ۲۰۴.
8. **کلید VAPID:** `PublicKey`/`PrivateKey` (base64url، P-256) از env. اگر `Subject` خالی باشد Web Push غیرفعال است و validator شروع در این حالت کلید نمی‌خواهد. یک endpoint عمومی برای کلید عمومی در قرارداد نیست ← یادداشت فرانت.

- [ ] **Step 1: تست‌های قرمز**
  - `WebPushCryptoTests`: بردار آزمون RFC 8291 Appendix A (کلیدها، salt و متن ثابت) ← خروجی دقیقاً برابر بدنه‌ی رمزشده‌ی RFC.
  - `VapidSignerTests`: JWT با `aud = scheme://host` endpoint، `exp = now + 12h` و `sub` تنظیمات ساخته می‌شود و امضای ES256 با کلید عمومی verify می‌شود.
  - `FcmPushSenderTests` (`StubHttpHandler`): بدنه‌ی دقیق message؛ ۴۰۴ ← `TokenGone`؛ ۵۰۳ ← `TransientFailure`؛ توکن OAuth یک بار برای دو ارسال گرفته می‌شود؛ لاگ‌ها توکن دستگاه را ندارند.
  - `WebPushSenderTests`: هدرهای `Authorization: vapid ...`، `Content-Encoding: aes128gcm`، `TTL`؛ ۴۱۰ ← `TokenGone`.
  - `NotificationDispatchTests` (fixture همه‌ی senderها را stub می‌کند): پذیرش سفارش ← یک پوش FCM به هر دستگاه مشتری؛ مشتری با `notifyOrders = false` ← هیچ پوش، ولی اعلان درون‌اپ هست؛ دستگاهی با ۴۰۴ ← حذف از `/me/devices` و دستگاه دیگر پوش گرفته است؛ `order_rejected` با قالب پیامک تنظیم‌شده ← یک پیامک به تلفن مشتری با token `[number]`؛ بدون قالب ← هیچ پیامک؛ `restaurant_new_order` ← Web Push به اشتراک‌های رستوران.
  - `NotificationDispatchIdempotencyTests`: sender دستگاه دوم بار اول `TransientFailure` می‌دهد ← پس از تلاش دوباره، دستگاه اول **یک** پوش و دستگاه دوم یک پوش گرفته‌اند؛ پیامک در دو بار پردازش فقط یک بار رفته است.
  - `RestaurantPushSubscribeTests`: webpush معتبر ← ۲۰۴؛ endpoint `http://` یا میزبان خارج از allow-list (`169.254.169.254`) ← ۴۰۰؛ `provider = other` ← ۴۰۰؛ ثبت تکراری همان token ← یک ردیف؛ اشتراک یازدهم ← قدیمی‌ترین حذف می‌شود؛ توکن مشتری ← ۴۰۳؛ token در لاگ و DB به‌صورت متن ساده نیست.
  - `RestaurantNotificationRealtimeTests`: سفارش نقدی تازه ← روی `/v1/r/stream` قاب `notification.created` با `data.unread == true` در ≤۵ ثانیه (علاوه بر `order.created` موجود).
- [ ] **Step 2:** قرمز. **Step 3:** پیاده‌سازی. **Step 4:** pre-pr سبز. **Step 5:** commit `feat(notifications): deliver push, web push and sms for notifications (KAN-62)`.

---

## یادداشت برای فرانت (مالک می‌فرستد)
1. `Quote.promo.message` کد ماشینی است (`PROMO_INVALID`، `PROMO_EXPIRED`، `PROMO_NOT_STARTED`، `PROMO_NOT_APPLICABLE`، `PROMO_FIRST_ORDER_ONLY`، `PROMO_MIN_ORDER`، `PROMO_EXHAUSTED`، `PROMO_USER_LIMIT`) و متن فارسی سمت اپ است.
2. `POST /orders` با کدی که بین quote و ثبت از دست رفته ۴۰۹ `PRICE_CHANGED` می‌دهد؛ اپ باید دوباره quote بگیرد.
3. `GET /promos` پارامتر اختیاری `cityId` را می‌پذیرد (افزوده به قرارداد).
4. `POST /foods/{id}/reviews` ممکن است ۴۰۳ `REVIEW_NOT_ALLOWED` و ۴۰۹ `ALREADY_REVIEWED` بدهد. نظر ممکن است بلافاصله در فهرست دیده نشود (در صف بررسی است).
5. پنل رستوران برای Web Push به کلید عمومی VAPID نیاز دارد: پیشنهاد `GET /r/push/config → {vapidPublicKey}` (در E9 فقط به‌صورت متغیر build فرانت؛ endpoint آن تصمیم فرانت است).
6. اپ پیک endpoint ثبت دستگاه ندارد؛ پوش پیک (مثلاً پیشنهاد تازه وقتی اپ در پس‌زمینه است) بدون آن ممکن نیست ← پیشنهاد `POST /c/devices` هم‌شکل `/me/devices`.
7. قالب پیامک‌ها باید در پنل ارائه‌دهنده ثبت و شناسه‌شان در تنظیمات گذاشته شود (کار عملیات، نه فرانت).

## Rulings و تصمیم‌های باز
**تصمیم لازم از مالک** (تا پاسخ، پیش‌فرض‌های این طرح پشت interface یا کلید تنظیمات ساخته می‌شوند):
1. **محدودیت ثبت نظر (B-44):** پیش‌فرض این است که فقط کسی که در ۳۰ روز اخیر آن غذا را تحویل گرفته نظر بدهد، یک نظر برای هر غذا و بدون ویرایش. (`IReviewEligibility` + `Reviews:EligibilityDays`.)
2. **تأیید خودکار:** پیش‌فرض `true` است برای نظرهای بدون flag، چون تا E11 صف بررسی ادمین وجود ندارد و با `false` هیچ نظری دیده نمی‌شود.
3. **هزینه‌ی تخفیف:** پیش‌فرض `FundedBy = platform` است (کمیسیون رستوران روی مبلغ پیش از تخفیف حساب می‌شود). مصرف آن در E10 است.
4. **رویدادهای پیامک:** پیشنهاد این است که رد، لغو رستوران، انقضا و بازپرداخت برای مشتری و انقضای مدرک برای پیک پیامک داشته باشند. با کلید تنظیمات قابل تغییر است و هزینه‌ی پیامک دارد.
5. **دسترسی FCM از سرور داخل ایران:** ممکن است `fcm.googleapis.com` یا `oauth2.googleapis.com` از سرور ایرانی در دسترس نباشد. اگر نیاز شد، یک `Notifications:Fcm:ProxyUrl` اختیاری اضافه می‌شود (کار زیرساخت، خارج از این طرح).
6. **پاداش دعوت** (`/me/invite`) در B-43 نیست و همچنان تصمیم باز است. E9 به آن دست نمی‌زند.

**Rulings سازنده‌ی طرح (۲۰۲۶-۱۲-۱۷):**
- کد نامعتبر در quote ← `err` و سفارش بدون تخفیف. از دست رفتن کد معتبر بین quote و ثبت ← ۴۰۹ `PRICE_CHANGED` تا مشتری بیشتر از مبلغی که دید نپردازد.
- اعلان پیک فقط ذخیره و پیامک می‌شود. اعلان درون‌اپ پیک endpoint قرارداد ندارد.
- Web Push داخلی است چون پکیج رایج MPL است. FCM با `Google.Apis.Auth` (Apache-2.0) کار می‌کند.
- مدیریت کد، کمپین، بنر، عبارت ممنوع و صف نظر در E11 (B-55، B-56) است. E9 فقط seed توسعه و متدهای دامنه را دارد.

**تصمیم‌های اجرایی T1 (2026-12-17):**
- برای حفظ رفتار checkout در E6، پیاده‌سازی موقت `IPromoEvaluator` کد خالی را `none` و کد غیرخالی را `PROMO_INVALID` برمی‌گرداند. مسیر رزرو در ثبت سفارش اسکلت است و T2 قواعد quote و رزرو را کامل می‌کند.
- `ITransactionalSms` شناسهٔ قالب را به نام قالب Kavenegar یا شناسهٔ عددی sms.ir نگاشت می‌کند. نام پارامترهای قالب پیامک تراکنشی در sms.ir به‌ترتیب `TOKEN1` تا `TOKEN3` است. در صورت فعال بودن fallback، شناسه باید در هر دو پنل معتبر باشد.
- تست یکپارچهٔ بوت، غذا را با دادهٔ fixture کاتالوگ می‌سازد. `seed-dev.sh` فقط برای محیط توسعه و خارج از fixture اجرا می‌شود.


**تصمیم‌های اجرایی T4 (2026-12-17):**
- ثبت پذیرش در Ordering هم‌زمان سفارش را به `PREPARING` می‌برد و تمدید هم رویداد `PREPARING` دارد. فیلد الحاقی `AcceptanceStarted` فقط در گذار پذیرش روی همان `OrderStatusChanged` تنظیم می‌شود تا قرارداد مصرف‌کننده‌های فعلی حفظ شود و تمدید اعلان پذیرش نسازد. رویداد صریح `ACCEPTED` هم برای اعلان پذیرفته می‌شود.
- توکن رستوران فقط شناسهٔ مدیر دارد. درخواست‌های واسط صندوق نام `ManagerUserId` را برای همین داده دارند و هندلر پیش از خواندن یا نوشتن، رستوران را با قرارداد Catalog پیدا می‌کند.
- اعتبارسنجی پایهٔ API کد `VALIDATION_FAILED` را با ۴۲۲ نگاشت می‌کند. مسیرهای اعلان برای پاسخ ۴۰۰ تعریف‌شده در این تسک، نگاشت محلی این کد را دارند.

- قرارداد پین‌شدهٔ مشتری `target` را اختیاری و از نوع object تعریف می‌کند و null را نمی‌پذیرد. وقتی مدل مقصد ندارد، فیلد در JSON حذف می‌شود.

**آماده‌سازی و موارد نیازمند تعیین تکلیف T5 (2026-12-17):**
- اسکلت T1 برای `WebPushCrypto` و `VapidSigner` موجود بود، ولی برای ساخت و آزمودن senderها و cache توکن FCM امضای سازنده‌ها و اسکلت `FcmPushSender`، `FcmAccessTokenProvider` و `WebPushSender` اضافه شد. رفتار تولیدی در این مرحله اضافه نشده است.
- قاعدهٔ ذخیرهٔ `sent` بعد از پاسخ ارائه‌دهنده، مقصدهای موفق ثبت‌شده را در retry رد می‌کند. اگر فرآیند بعد از پذیرش پیام توسط ارائه‌دهنده و پیش از ثبت `sent` متوقف شود، ارسال دوباره ممکن است. تضمین مطلق «هیچ پیام تکراری پس از crash» به کلید idempotency سمت ارائه‌دهنده نیاز دارد که در این طرح برای پوش و پیامک تعریف نشده است.
- قاعدهٔ Web Push به `Urgency: high` فقط برای `restaurant_new_order` نیاز دارد، ولی قرارداد `PushMessage` نوع اعلان را به sender نمی‌دهد و همان مدل را به‌عنوان payload مشخص می‌کند. نوع اعلان باید به‌صورت metadata ارسال منتقل شود تا شکل JSON ثابت بماند.

- قرارداد پین‌شدهٔ مشتری برای `/me/devices` فقط `POST` ثبت دارد. تست حذف توکن مرده باید نبود آن را از طریق `IPushDeviceDirectory` بررسی کند و تحویل به دستگاه دیگر را هم بسنجد.

- توکن نشست رستوران شناسهٔ مدیر دارد؛ ثبت پوش مانند صندوق اعلان با قرارداد Catalog شناسهٔ رستوران را resolve می‌کند. مقدار بازپرداخت به‌صورت عدد nullable در اعلان ذخیره می‌شود تا پیامک آن را از متن ترجمه‌شده استخراج نکند.

## چک‌لیست پایان هر برانچ
- `bash scripts/pre-pr.sh` سبز (برای T1 با `--image`)؛ build بدون هشدار؛ `scripts/verify-repo.sh` بدون حرف فارسی خارج از `.md`.
- تست‌های guard-rail: هر request validator دارد؛ هر endpoint تازه policy و rate-limit صریح دارد؛ تست معماری endpoint لاغر و مرز ماژول سبز است.
- Scalar/OpenAPI: summary، مثال و پاسخ‌های ۴۰۰/۴۰۱/۴۰۳/۴۰۴/۴۰۹/۴۲۹ برای هر endpoint تازه.
- k6 تسک با p95 خواندن ≤۲۰۰ms و نوشتن ≤۴۰۰ms.
- هیچ توکن، کلید، موبایل، متن نظر یا کد تخفیف کامل در لاگ (تست `FakeLogCollector` در T2، T3 و T5).
- PR جدا با Conventional Commit و کلید Jira؛ پس از باز کردن، `gh pr checks` تا سبز شدن.
