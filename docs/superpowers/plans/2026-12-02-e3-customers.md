# E3 مشتری (Customers) + باقی‌مانده‌های E0..E2 — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: superpowers:executing-plans (یا subagent-driven-development). قدم‌ها با `- [ ]` علامت می‌خورند. **قبل از هر چیز `CLAUDE.md` و اسکیل `dotnet-security` را بخوانید.**
> **وضعیت این سند:** پلن اجرایی است؛ هنوز هیچ تست قرمز یا کدی برای آن نوشته نشده. تصمیم‌های مالک در ۲۰۲۶-۱۲-۰۴ گرفته شد (بخش ۳)؛ قدم بعد تست‌های قرمز هر تسک (روش «Opus برنامه و تست قرمز، Sonnet پیاده‌سازی»).

**Goal:** Epic E3 (KAN-7) = تسک‌های خودش (B-19..B-21) **به‌اضافه‌ی هر کار انجام‌نشده‌ی E0..E2** که در بررسی ۲۰۲۶-۱۲-۰۲ پیدا شد. این انتقال فقط در همین سند و حافظه‌ی Claude است؛ در Jira تسک‌ها سر Epic خودشان می‌مانند.

**Architecture:** ماژول تازه‌ی `src/Modules/Customers` (schema `customers`) با `dotnet new dokoon-module`. ارتباط با Identity و Geo فقط از راه `*.Contracts`. CQRS با `Mediator`؛ endpoint لاغر (bind ← یک `Send` ← `ToHttpResult`).

**Spec:** طراحی بخش ۵ (Customers) و ۸/۱۲ (هویت) · `docs/TASKS-BACKEND.md` · قرارداد مشتری `contract/dokoon-openapi.yaml` (`/me`، `/me/settings`، `/me/devices`، `/me/invite`، `/addresses`، `/addresses/{id}`، `/favorites/restaurants`).

---

## ۱. نتیجه‌ی بررسی E0..E2 (۲۰۲۶-۱۲-۰۲، روی `main` = `1691f9d`)

| Epic | تسک | وضعیت در کد | Jira (پس از به‌روزرسانی) |
|---|---|---|---|
| E0 | B-01..B-10 (KAN-17..26) | همه مرج شده‌اند | همه Done؛ Epic KAN-4 ← Done |
| E1 | B-11 OTP (KAN-27) | مرج (PR #12) | Done (برچسب `blocked-by-decision` برای ارائه‌دهنده‌ی پیامک باقی است) |
| E1 | B-12 نشست (KAN-28) | مرج (PR #13) | Done |
| E1 | B-13 endpointهای ورود (KAN-29) | مرج (PR #14) | Done |
| E1 | **B-14 ادمین (KAN-30)** | **انجام نشده** — هیچ TOTP/permission/audit در کد نیست | Idea |
| E1 | **B-15 بن/تعلیق (KAN-31)** | **انجام نشده** — فقط `User.Suspend()` در دامنه هست؛ رویداد، Inbox و ابطال همه‌ی نشست‌ها نیست | Idea |
| E2 | B-16 Geo (KAN-32)، B-17 Content (KAN-33)، B-18 Media (KAN-34) | مرج (PR #15، #16، #17) | Done؛ Epic KAN-6 ← Done |

Epic E1 (KAN-5) در Jira «In Progress» می‌ماند چون KAN-30 و KAN-31 باز هستند.

### بدهی‌های ثبت‌شده در پلن‌های قبلی (بخشی از تسک‌های Done، ولی انجام نشده)
| از | مورد |
|---|---|
| E0/E1 | **Mapperly نصب نیست** (قاعده‌ی `CLAUDE.md`: «DTO + Mapperly»)؛ نگاشت‌ها دستی است. |
| E0 | Scalar در production پشت policy `admin` است، ولی تا B-14 هیچ کس نمی‌تواند ادمین شود (یعنی عملاً بسته است، که امن است). |
| E0..E1 | منبع متن فارسی `message` خطاها (تصمیم مالک، از E0 باز). |
| B-11 | ارسال پیامک از راه Outbox (الان `SendOtpAsync` داخل تراکنش و قفل advisory اجرا می‌شود)؛ ارائه‌دهنده‌ی واقعی (`KavenegarSmsSender` فقط اسکلت است). |
| B-11/B-12 | job نگهداری: پاک‌سازی `otp_challenges` و `sessions` قدیمی. |
| B-13 | PR قرارداد فرانت: `bearerFormat: JWT` ← توکن مات؛ `/c/auth/refresh`، `/c/auth/logout`، `/c/auth/csrf`؛ بدنه‌ی verify پیک (`Me`). |
| B-16 | داده‌ی نمونه‌ی dev برای شهر/محدوده (`deploy/db/seed/*.geojson` با نام‌های ASCII) ساخته نشده. |
| B-18 | «اندازه‌های متعدد تصویر» (در شرح KAN-34) پیاده نشده؛ فقط یک نسخه با ضلع حداکثر ۲۰۴۸. |
| B-18 | موارد جزئی بازبینی: جهت‌های آینه‌ای EXIF، تست ۴۱۳ با بدنه‌ی بزرگ‌تر، تست قرارداد `{id,url}`، URL امضاشده در `IUploadQuery` برای ماژول‌های دیگر، ساخت bucket هنگام deploy، تست دود Skia داخل ایمیج، guard-rail برای `AllowAnonymous`، پاک‌سازی شیءهای بی‌صاحب. |

**به E3 منتقل نمی‌شوند (جایشان درست است):** `continue-on-error` در `oasdiff` (B-58)، `PendingPartnerStatusReader` (E5)، نمایش عمومی عکس غذا و **اندازه‌های متعدد تصویر** (B-26، تصمیم مالک ۲۰۲۶-۱۲-۰۴)، **B-21 علاقه‌مندی‌ها** (کامل به E4، تصمیم مالک ۲۰۲۶-۱۲-۰۴)، adapterهای نشان/بلد (اولین کاربرد واقعی: B-32 و B-38؛ قرارداد B-20 endpointی برای reverse geocoding ندارد)، CSRF برای multipart پیک (B-29).

---

## ۲. تسک‌های E3 (ترکیبی)

| # | تسک | Jira | برانچ | وابسته |
|---|---|---|---|---|
| T0 | آماده‌سازی: Mapperly، Specification pattern، صفحه‌بندی فهرست‌ها، داده‌ی نمونه‌ی Geo | KAN-7 | `feature/KAN-7-e3-groundwork` | — |
| T1 | B-15 بن/تعلیق ← ابطال همه‌ی نشست‌ها | KAN-31 | `feature/KAN-31-revocation` | T0 |
| T2 | B-19 پروفایل مشتری (`/me*`) | KAN-35 | `feature/KAN-35-customer-profile` | T1 |
| T3 | B-20 آدرس‌ها با بررسی محدوده | KAN-36 | `feature/KAN-36-addresses` | T2 |
| T4 | B-14 ورود ادمین (OTP + رمز عبور)، permission، audit | KAN-30 | `feature/KAN-30-admin-auth` | T1 |
| T5 | بدهی‌های هویت: پیامک از Outbox + job نگهداری | KAN-5 | `feature/KAN-5-identity-debts` | T1 |
| T6 | بدهی‌های رسانه (موارد بازبینی B-18) | KAN-34 | `feature/KAN-34-media-followups` | T0 |
| T8 | PR قرارداد فرانت (بدهی B-13 + صفحه‌بندی + متن خطا از روی `code` + هر تغییر E3) | — | در مخزن فرانت | T2، T3 |

**ترتیب:** T0 ← T1 ← (T2 ← T3) ‖ T4 ‖ T5 ‖ T6. T8 در پایان T3. (T7 = B-21 به E4 رفت.)
پشته‌ای مثل E2: T2/T3/T4 همه `Program.cs`، `Dokoon.slnx`، `Dockerfile` و `ApiStackFixture` را عوض می‌کنند؛ پس کد به‌ترتیب می‌رود (rebase هر برانچ روی قبلی) حتی اگر در Jira موازی باشند. T5 و T6 فایل مشترک کمی دارند و می‌توانند موازی بروند.

---

## ۳. تصمیم‌های مالک (گرفته‌شده ۲۰۲۶-۱۲-۰۴)
1. **حذف حساب:** غیرفعال‌سازی و ابطال نشست‌ها فوری؛ داده‌ی شخصی (نام، آدرس‌ها، توکن پوش) پس از **۳۰ روز** ناشناس می‌شود (job). ورود دوباره با همان شماره = **کاربر کاملاً تازه** (حساب قدیمی برنمی‌گردد).
2. **کد دعوت:** فعلاً **فقط ثبت**. هر کاربر کد یکتا دارد؛ `referredBy` یک‌بار و فقط پیش از اولین سفارش ذخیره می‌شود؛ پاداش در E9 تعریف می‌شود. متن/لینک `/me/invite` از تنظیمات (`Content:Invite:*`)، بدون متن فارسی در کد.
3. **آدرس‌ها:** سقف **۲۰** آدرس برای هر کاربر؛ حذف (`DELETE /addresses/{id}`) هم هست.
4. **صفحه‌بندی (قاعده‌ی کل پروژه):** هر endpoint فهرستی که با داده یا با کاربر رشد می‌کند صفحه‌بندی cursor دارد (`CursorCodec` موجود در E0). در E3 شامل `GET /addresses` است. فهرست‌های کوچک و ثابتی که ادمین می‌چیند (`/cities`، `/r/doc-types`، `/c/doc-types`، `/r/reject-reasons`) معاف‌اند؛ این استثنا در Rulings ثبت شود. قرارداد فعلی این فهرست‌ها را آرایه‌ی ساده می‌گوید ← تغییر شکل در PR قرارداد (T8).
5. **Specification pattern (قاعده‌ی کل پروژه):** شرط‌های query (فیلتر، مرتب‌سازی، صفحه‌بندی) به‌صورت Specification نوشته می‌شوند، نه LINQ پراکنده در repositoryها. پیاده‌سازی در T0.
6. **ادمین (به‌جای TOTP):** ورود هر نشست = **کد پیامکی + رمز عبور**. رمز ادمین اول از env می‌آید (`Admin__BootstrapPhone`، `Admin__BootstrapPassword`)؛ اگر هیچ ادمینی نیست، هنگام شروع ساخته می‌شود. ادمین‌های بعدی را ادمین با permission می‌سازد و آن‌ها در **اولین ورود** رمز خود را تعیین می‌کنند. TOTP/Google Authenticator حذف شد.
7. **اندازه‌های متعدد تصویر** ← B-26. **B-21 علاقه‌مندی‌ها** ← E4.
8. **متن فارسی خطاها:** بک‌اند `code` پایدار و `message` انگلیسی می‌دهد؛ اپ‌ها متن فارسی را از روی `code` نشان می‌دهند. PR قرارداد (T8) توضیح `message` را عوض می‌کند.
9. **OTP (قاعده‌ی کل پروژه):** کد با مولد رمزنگاری‌شده (`RandomNumberGenerator.GetInt32`)، هرگز `Random`/`Math.Random`؛ hash با salt، مقایسه‌ی زمان-ثابت. پیاده‌سازی فعلی B-11 همین است؛ تست `Otp_codes_come_from_a_cryptographic_generator` (تست معماری: هیچ `System.Random` در Identity) اضافه شود.

10. **پیامک (۲۰۲۶-۱۲-۰۴):** **کاوه‌نگار** و **sms.ir** هر دو. `Identity:SmsProvider` ∈ {`Fake`، `Kavenegar`، `SmsIr`} و `Identity:SmsFallbackProvider` اختیاری (پیش‌فرض: اصلی کاوه‌نگار، جایگزین sms.ir). ارسال کد با سرویس «verify/lookup» هر دو (الگوی ثبت‌شده در پنل، نه متن آزاد). کلیدها فقط از env، fail-closed وقتی آن ارائه‌دهنده انتخاب شده. جزئیات در T5.
11. **نقشه (۲۰۲۶-۱۲-۰۴):** **نشان** و **بلد** طبق بخش «نقشه» پلن E2. adapterها در Geo (T7): reverse geocoding با هر دو (اصلی نشان، جایگزین بلد)، ماتریس فاصله فقط نشان. هیچ endpoint تازه‌ای در E3 نیست؛ مصرف در B-32 و B-38.

---

## ۴. جزئیات تسک‌ها

### T0 — آماده‌سازی
- `Riok.Mapperly` (Apache-2.0؛ بررسی مجوز و آخرین نسخه) در `Directory.Packages.props`؛ استفاده از Customers به بعد. نگاشت‌های دستی موجود (Identity/Geo/Content/Media) **بازنویسی نمی‌شوند** مگر تست guard-rail بخواهد؛ تصمیم در Rulings ثبت شود.
- **Specification:** `Specification<T>` در `BuildingBlocks.Application` (شرط به‌صورت `Expression`، مرتب‌سازی، `Take`، شرط cursor؛ بدون وابستگی به EF) + `SpecificationEvaluator` در `BuildingBlocks.Infrastructure` که روی `IQueryable` اعمال می‌کند. پکیج آماده (`Ardalis.Specification`، MIT) فقط اگر مجوز و نسخه بررسی شد و کوچک‌تر از نوشتن خودمان بود؛ انتخاب در Rulings.
- **صفحه‌بندی:** `PageRequest(cursor, limit)` و `Page<T>(items, nextCursor)` روی `CursorCodec` موجود؛ cursor روی `(sortKey, id)` با UUIDv7؛ `limit` پیش‌فرض ۲۰، حداکثر ۵۰، validator. guard-rail: هر endpoint `GET` که آرایه برمی‌گرداند یا `Page<T>` دارد یا در فهرست معاف (`ExemptFromPaging`) است.
- `deploy/db/seed/geo-dev.geojson` (یک شهر ASCII با یک محدوده) + اسکریپت بارگذاری فقط برای Development (`scripts/seed-dev.sh`)؛ در production اجرا نمی‌شود.
- **تست‌ها اول:** `RepoTests`: فایل seed معتبر است و حرف فارسی ندارد؛ seed دوبار اجرا شود بدون تکرار. Specification: شرط، ترتیب و cursor روی Postgres واقعی؛ cursor دست‌کاری‌شده ← ۴۰۰؛ `limit` بیش از ۵۰ ← ۴۲۲؛ صفحه‌ها هم‌پوشانی و جاافتادگی ندارند حتی با درج هم‌زمان. guard-rail صفحه‌بندی. تست معماری «هیچ `System.Random` در کد تولید»

### T1 — B-15 بن/تعلیق ← ابطال (KAN-31)
- رویداد یکپارچه‌سازی `SubjectSuspended(userId, reason, occurredAt)` و `SubjectReinstated(userId)` در `Dokoon.Modules.Identity.Contracts`.
- Identity: مصرف‌کننده با Inbox (`TryMarkProcessedAsync`) ← `User.Suspend()` + `SessionRevoker` روی **همه‌ی خانواده‌ها** + حذف کلیدهای Redis. همچنین command داخلی `SuspendUserCommand` برای B-51/B-53 (ادمین).
- `RequestOtpCommandHandler` و `SignInWithOtp`: کاربر تعلیق‌شده ← همان پاسخ عمومی (enumeration نشود؛ پیامک فرستاده نشود).
- **تست‌ها اول:** `Suspension_revokes_every_session_of_the_user`، `Next_request_after_suspension_is_401`، `Duplicate_event_is_processed_once`، `Suspended_user_cannot_request_a_new_otp`، `Suspended_user_gets_the_same_response_as_unknown`، `Reinstated_user_can_sign_in_again`، و تست یکپارچه با Postgres + Redis (`Revocation_evicts_every_cache_entry`).
- Review focus: ابطال روی اتصال جدا commit شود (مثل B-12) تا rollback آن را برنگرداند.

### T2 — B-19 پروفایل مشتری (KAN-35)
**ماژول:** `Customers` با `CustomerProfile` (`UserId` = شناسه‌ی Identity، `Name` ≤ ۶۰، `CityId?`، `ReferralCode` یکتا، `ReferredBy?`، `DeletedAt?`)، `CustomerSettings` (`NotifyOrders/Promos/News`، پیش‌فرض true/true/false)، `PushDevice` (`Channel` ∈ fcm|webpush|other، `Platform`، `TokenHash` + توکن رمزنگاری‌شده با Data Protection، `LastSeenAt`).

| مسیر | Command/Query | نکته |
|---|---|---|
| `GET /v1/me` | `GetMeQuery` | `phone` از `IUserDirectory` (Identity.Contracts)؛ `unreadNotifications`/`activeOrders` از interfaceهایی با پیاده‌سازی صفر تا E6/E9 |
| `PATCH /v1/me` | `UpdateMeCommand` | `cityId` با `IServiceAreaQuery`/فهرست شهر فعال؛ `referralCode` فقط یک‌بار، نه کد خود کاربر |
| `DELETE /v1/me` | `DeleteAccountCommand` | `DeletedAt` + انتشار `SubjectSuspended(reason: account-deleted)` از Outbox ← T1؛ ۲۰۴ و idempotent. ورود بعدی با همان شماره کاربر تازه می‌سازد (Identity: `User` قدیمی `Deleted`، شماره آزاد). job ناشناس‌سازی پس از ۳۰ روز |
| `GET/PUT /v1/me/settings` | `GetSettingsQuery`/`UpdateSettingsCommand` | PUT کل شیء |
| `POST /v1/me/devices` | `RegisterDeviceCommand` | upsert روی `TokenHash`؛ توکن هرگز در لاگ؛ سقف دستگاه (۱۰) |
| `GET /v1/me/invite` | `GetInviteQuery` | کد از پروفایل؛ لینک/متن از تنظیمات |

- همه با policy `customer` (گروه `/me`)؛ rate-limit عمومی؛ `/me/devices` budget جدا.
- پروفایل **lazy** ساخته می‌شود (اولین `GET /me`) یا با رویداد `UserRegistered` از Identity (پیشنهاد: رویداد، تا `AuthResult.user` هم `name`/`cityId` داشته باشد). `logout` مشتری: رویداد برای حذف توکن پوش دستگاه (قرارداد: «Revoke refresh token + push token»).
- **تست‌ها اول:** `Deleted_account_data_is_anonymized_after_30_days_only`، `Signing_in_after_deletion_creates_a_new_user`، `Referral_can_be_set_once_and_only_before_first_order`، دامنه (`Name` خالی/بلند، `ReferralCode` یکتا و غیرقابل حدس با `RandomNumberGenerator`، ارجاع به خود رد)، handlerها با fake، یکپارچه (schema `customers` با role اپ، یکتایی کد)، HTTP (۴۰۱ بی‌توکن، ۴۰۳ توکن رستوران، حذف ← درخواست بعدی ۴۰۱، `PATCH` با `cityId` ناشناس ← ۴۲۲)، قرارداد (`User`، `Settings`، invite)، k6 `perf/k6/customers/me.js`.

### T3 — B-20 آدرس‌ها (KAN-36)
- `Address` aggregate در Customers: `Title` ≤ ۴۰، `FullText` ≤ ۳۰۰، `Plaque`، `Unit`، `Location` (`GeoPoint`)، `RecipientName`، `RecipientPhone` (`PhoneNumber`)، `CityId` (لحظه‌ی ذخیره)، `DeletedAt` (حذف نرم؛ سفارش‌های قدیمی snapshot دارند).
- `POST /v1/addresses` ← `IServiceAreaQuery.CityAtAsync`؛ بیرون ← ۴۲۲ `OUT_OF_ZONE`؛ آدرس بیست‌ویکم ← ۴۲۲ `ADDRESS_LIMIT_REACHED`. `PATCH` همان بررسی محدوده. `GET` با `inZone` **در لحظه‌ی خواندن** (محدوده‌ها عوض می‌شوند). `DELETE` (حذف نرم) ← ۲۰۴؛ آدرس حذف‌شده در سقف ۲۰ شمرده نمی‌شود.
- **IDOR:** هر query با Specification‌ای که `UserId` را اجباری دارد (`OwnedAddressesSpec`)؛ آدرس دیگری ← ۴۰۴ (نه ۴۰۳).
- **صفحه‌بندی:** `GET /addresses?cursor=&limit=` ← `Page<Address>` (تصمیم ۴)؛ ترتیب: جدیدترین اول. شکل تازه در PR قرارداد (T8).
- Contracts برای B-32: `ICustomerAddressQuery.GetOwnedAsync(addressId, userId)`.
- **تست‌ها اول:** ترتیب `lat/lng` (مثل B-16)، نقطه روی مرز = داخل، ۴۲۲ بیرون محدوده، آدرس کاربر دیگر ۴۰۴ (هم `PATCH` و هم `DELETE`)، آدرس بیست‌ویکم ← ۴۲۲ و پس از حذف یکی دوباره مجاز، دو `POST` هم‌زمان در آدرس بیستم فقط یکی موفق، صفحه‌بندی (۲۰ آدرس با `limit=5` ← ۴ صفحه بدون تکرار)، `inZone` پس از غیرفعال شدن محدوده false، شماره‌ی گیرنده‌ی فارسی-رقم نرمال می‌شود، لاگ بدون آدرس/موبایل. k6 `perf/k6/customers/addresses.js`.

### T4 — B-14 ادمین (KAN-30)
- ورود هر نشست (تصمیم ۶): `POST /v1/admin/auth/otp/request` ← `POST /v1/admin/auth/verify` با **کد پیامکی + رمز عبور** در یک درخواست (پیشنهاد: یک مرحله تا توکن موقت میانی لازم نباشد) ← نشست ادمین ۱۲ ساعت (B-12). OTP همان سازوکار B-11 با audience `admin`، فقط برای شماره‌های `admin_users`؛ شماره‌ی غیرادمین همان پاسخ عمومی می‌گیرد و پیامکی نمی‌رود.
- **رمز عبور:** hash با PBKDF2-SHA256 داخلی .NET (`Rfc2898DeriveBytes.Pbkdf2`، ۶۰۰٬۰۰۰ تکرار، salt تصادفی ۱۶ بایتی، فرمت نسخه‌دار مثل `OtpHasher`) یا Argon2id اگر پکیج MIT بررسی شد؛ مقایسه با `FixedTimeEquals`؛ حداقل ۱۲ کاراکتر؛ ۵ خطای پشت‌سرهم ← قفل ۱۵ دقیقه (روی اتصال جدا، مثل `OtpAttemptGate`، تا rollback شمارنده را برنگرداند)؛ پاسخ خطای رمز و کد یکسان (`UNAUTHORIZED`).
- **ادمین اول:** اگر جدول `admin_users` خالی است، هنگام شروع از `Admin__BootstrapPhone` و `Admin__BootstrapPassword` ساخته می‌شود (فقط hash ذخیره می‌شود؛ همه‌ی permissionها؛ رویداد audit). اگر ادمینی هست، این env نادیده گرفته می‌شود و لاگ هشدار می‌دهد که حذفش کنید. Production: نبودِ ادمین و نبودِ env ← شروع اپ شکست نمی‌خورد ولی هیچ ورودی ممکن نیست (لاگ). `.env.example`: هر دو `CHANGE_ME`؛ `verify-repo.sh` چک کند.
- **ادمین‌های بعدی:** ادمین با `admins.manage` شماره را ثبت می‌کند (بدون رمز)؛ در **اولین ورود**، پس از کد پیامکی، `POST /v1/admin/auth/password` (توکن یک‌بارمصرف ۱۰ دقیقه‌ای که فقط همین کار را مجاز می‌کند) رمز را تعیین می‌کند. تغییر رمز بعدی با کد پیامکی تازه + رمز قبلی؛ تغییر رمز همه‌ی نشست‌های دیگر آن ادمین را باطل می‌کند.
- `Permission` (رشته‌های ثابت مثل `users.ban`)، `AdminUser.Permissions`، policy پویا `perm:<name>` با `IAuthorizationPolicyProvider`؛ deny-by-default در HTTP **و** Application (`IRequirePermission` + pipeline behavior).
- `AuditEntry` append-only (role اپ فقط INSERT/SELECT؛ تست با role اپ که UPDATE/DELETE شکست بخورد) در همان تراکنش command.
- Scalar در production با همین policy واقعاً قابل‌استفاده می‌شود.
- **تست‌ها اول:** `Sign_in_needs_both_sms_code_and_password`، `Wrong_password_and_wrong_code_give_the_same_response`، `Five_wrong_passwords_lock_for_15_minutes_even_after_rollback`، `Password_is_stored_only_as_a_versioned_hash`، `Bootstrap_admin_is_created_only_when_no_admin_exists`، `Bootstrap_env_is_ignored_once_an_admin_exists`، `New_admin_must_set_a_password_on_first_sign_in`، `Set_password_token_works_once_and_only_for_that_route`، `Password_change_revokes_other_sessions`، `Non_admin_phone_gets_the_generic_otp_response`، `Admin_endpoint_without_permission_is_403`، `Every_admin_endpoint_declares_a_permission`، `Audit_entry_is_written_in_the_same_transaction`، `Audit_rows_cannot_be_updated_by_the_app_role`، `Admin_session_expires_after_12_hours`.

### T5 — بدهی‌های هویت (KAN-5)
- `SendOtpAsync` از داخل تراکنش به Outbox (`OtpSmsRequested`)؛ قفل advisory دیگر منتظر ارائه‌دهنده نمی‌ماند. کد OTP در payload Outbox **رمزنگاری‌شده** (Data Protection)، نه متن ساده؛ پس از ارسال پاک شود.
- `BackgroundService` نگهداری: حذف `otp_challenges` منقضی‌شده‌ی قدیمی‌تر از ۲۴ ساعت و `sessions` باطل/منقضی‌شده‌ی قدیمی‌تر از ۳۰ روز، دسته‌ای و با `TimeProvider`.
- ارائه‌دهنده‌ی واقعی فقط پس از تصمیم ۷.
- **تست‌ها اول:** `Otp_sms_is_sent_only_after_commit`، `Rolled_back_request_sends_no_sms`، `Outbox_payload_has_no_plain_code`، `Cleanup_removes_only_old_rows`.

### T6 — پیگیری‌های رسانه (KAN-34)
- موارد جزئی بازبینی B-18 (بخش ۱)، هر کدام با تست قرمز: جهت‌های آینه‌ای EXIF، ۴۱۳ برای بدنه‌ی بزرگ‌تر از سقف Kestrel، تست قرارداد `{id,url}`، `IUploadQuery.SignedUrlAsync`، ساخت bucket در deploy (نه فقط اولین put)، تست دود Skia در ایمیج (`DockerTests`)، guard-rail «هر `AllowAnonymous` در فهرست مجاز است».
- job پاک‌سازی شیءهای بی‌صاحب (ردیف DB ندارند، قدیمی‌تر از ۲۴ ساعت).
- (اندازه‌های متعدد تصویر به B-26 رفت.)

### B-21 علاقه‌مندی‌ها ← E4
تصمیم مالک: کامل به E4، پس از B-22. یادداشت برای پلن E4: جدول `customers.favorite_restaurants (user_id, restaurant_id, created_at)`، `PUT`/`DELETE` idempotent، `GET` صفحه‌بندی‌شده با `RestaurantCard` از `Catalog.Contracts`.

### T8 — PR قرارداد فرانت
- `bearerFormat`، مسیرهای `/c/auth/{refresh,logout,csrf}`، پاسخ verify پیک.
- صفحه‌بندی: `GET /addresses` ← `{items, nextCursor}` با `cursor`/`limit` (و الگوی مشترک برای فهرست‌های بعدی).
- `Error.message` ← «متن انگلیسی برای لاگ/توسعه‌دهنده؛ متن کاربر را اپ از روی `code` می‌سازد» + فهرست کدهای تازه (`OUT_OF_ZONE`، `GEO_INVALID`، `ADDRESS_LIMIT_REACHED`، `UPLOAD_*`). پس از مرج، `ref` در `contracts/contracts.lock` در PR جدا.

---

## ۵. قواعد سراسری E3
- همه‌ی قواعد `CLAUDE.md`: CQRS، endpoint لاغر، **هیچ حرف فارسی در کد/تست/migration** (ارقام فارسی با escape؛ بعد از Write حتماً `bash scripts/verify-repo.sh`)، TDD، بدون راز، `TimeProvider`، `Ids.New()`.
- ماژول تازه: پروژه‌ها در `Dokoon.slnx`، ماژول در `Program.cs`، bundle `efbundle-customers` در Dockerfile + `DockerTests`، migration در `ApiStackFixture.MigrateAsync`.
- لاگ هرگز موبایل، آدرس، مختصات دقیق یا توکن پوش را ثبت نمی‌کند.
- قبل از هر PR: `bash scripts/pre-pr.sh --image`؛ تا `gh pr checks` سبز نشده کار تمام نیست. بعد از هر تسک بخش «Rulings» همین سند پر شود.
- گیرهای E2 را تکرار نکنید (بخش «تحویل به اجراکننده» در پلن E2: CRLF پایتون، heredoc بلند، gitleaks روی راز تست، `test-projects.sh`).

## ۶. Jira
- به‌روزرسانی ۲۰۲۶-۱۲-۰۲: KAN-27، 28، 29، 32، 33، 34 و Epicهای KAN-4 و KAN-6 ← Done.
- KAN-30 و KAN-31 در Jira زیر E1 می‌مانند (انتقال فقط در این سند). با شروع هر تسک: In Progress؛ با PR: Testing؛ با مرج: Done.

---

## ۷. تحویل به اجراکننده (Sonnet) — وضعیت ۲۰۲۶-۱۲-۰۴

همه‌ی تست‌های قرمز و اسکلت‌ها نوشته و commit شده‌اند. کار اجراکننده: سبز کردن تست‌ها **بدون عوض کردن تست** (اگر تستی غلط است، دلیل را در Rulings بنویس و از مالک بپرس).

### پشته‌ی برانچ‌ها (هر کدام روی قبلی)
| ترتیب | برانچ | worktree | commit | محتوا |
|---|---|---|---|---|
| 1 | `feature/KAN-7-e3-groundwork` | `.worktrees/KAN-7` | `3632cda` | T0: Specification، صفحه‌بندی، seed توسعه + همین پلن |
| 2 | `feature/KAN-31-revocation` | `.worktrees/KAN-31` | `c868754` | T1: outbox dispatcher، `SubjectSuspended`، ابطال آنی |
| 3 | `feature/KAN-35-customer-profile` | `.worktrees/KAN-35` | `483e8cc` | T2: ماژول Customers، پروفایل، حذف حساب |
| 4 | `feature/KAN-36-addresses` | `.worktrees/KAN-36` | `7200254` | T3: آدرس‌ها |
| 5 | `feature/KAN-30-admin-auth` | `.worktrees/KAN-30` | `e4f148f` | T4: ادمین، `PermissionBehavior`، audit |
| 6 | `feature/KAN-5-identity-debts` | `.worktrees/KAN-5` | `5b8a0bc` | T5: SMS از outbox، کاوه‌نگار + sms.ir + fallback، پاک‌سازی |
| 7 | `feature/KAN-34-media-followups` | `.worktrees/KAN-34` | `46e73d9` | T6: EXIF، self-test، orphan cleanup، URL امضاشده، 413 |
| 8 | `feature/KAN-7-map-providers` | `.worktrees/KAN-7-maps` | `a1e7bd7` | نشان + بلد (reverse geocode، distance matrix) |

- ترتیب اجرا همین ترتیب است. بعد از سبز شدن هر برانچ، برانچ‌های بالاتر با `git rebase --update-refs` روی آن جابه‌جا شوند (یا یکی‌یکی `git rebase <پایین‌تر>`).
- PR هر برانچ base = برانچ پایینی. مرج فقط با مالک.
- فایل‌های `contracts/*.yaml` gitignore هستند: در هر worktree تازه از ریشه کپی شوند، وگرنه تست‌های قرارداد شکست می‌خورند.

### الگوی اسکلت
- متدهای اسکلت `throw new NotImplementedException()` دارند. فایل‌هایی که پارامتر سازنده‌ی خوانده‌نشده دارند با این دو خط شروع می‌شوند و هنگام پیاده‌سازی **باید این pragma حذف شود**:
  `// TDD skeleton (E3): ...` و `#pragma warning disable CS9113`. با `grep -rn "TDD skeleton" src` همه پیدا می‌شوند؛ در پایان E3 نباید هیچ‌کدام بماند.
- validatorها، پیکربندی EF، migrationها، wiring و endpointهای لاغر واقعی‌اند؛ دست نزنید مگر تست بخواهد.

### کارهایی که فقط در wiring مانده (تست‌ها انتظارشان را دارند)
- ثبت سرویس‌های غیرفعال: `AdminBootstrapper`، `OtpSmsConsumer`، `AddOutboxDispatcher<IdentityDbContext>` و `<CustomersDbContext>`، `IdentityCleanup`، `AccountAnonymizer`، `StorageBucketInitializer`، `OrphanObjectCleanup`، `MapOptionsValidator` با `ValidateOnStart`، و consumerهای `SubjectSuspended`/`SubjectReinstated`.
- migration تازه‌ی Identity: `REVOKE UPDATE, DELETE ON identity.audit_entries FROM dokoon_app` (audit فقط افزودنی).
- `RequestOtpCommandHandler`: پارامتر `ISmsSender` حذف شود؛ ارسال فقط از outbox (`OtpSmsRequested` ← `OtpSmsConsumer`). تست‌های HTTP که بلافاصله `FakeSmsSender.Sent` را می‌خوانند باید منتظر dispatch بمانند (poll کوتاه، نه `Task.Delay` ثابت).
- `DokoonApiFactory` در Production کاوه‌نگار را برمی‌دارد: کلید و template مصنوعی در زمان اجرا بسازد (نه رشته‌ی ثابت؛ gitleaks).
- validator گزینه‌های Identity: `SmsProvider` و `SmsFallbackProvider` فقط از `{Fake, Kavenegar, SmsIr}`، fallback ≠ اصلی، و کلید/template provider انتخاب‌شده الزامی (Fake در Production ممنوع، مثل قبل).
- کلیدهای env تازه در `docker-compose*.yml`؛ `efbundle-customers` در Dockerfile.
- `--self-test-media` در `Program.cs`، `ci.yml` و `scripts/pre-pr.sh`.
- 413: بدنه‌ی problem با کد `UPLOAD_TOO_LARGE` (نه 413 خالی Kestrel).
- Data Protection: کلیدها باید بین نمونه‌ها مشترک و پایدار باشند (`PersistKeysToDbContext` یا دایرکتوری volume)؛ وگرنه کد OTP محافظت‌شده بعد از restart باز نمی‌شود.

### نکته‌های ارائه‌دهنده‌ها (قبل از پیاده‌سازی با مستند رسمی تطبیق داده شود)
- **کاوه‌نگار:** `GET {BaseUrl}/v1/{ApiKey}/verify/lookup.json?receptor=..&token=..&template=..`؛ وضعیت در `return.status` (۲۰۰ = موفق). کلید در URL است ← لاگ HttpClient حذف شده (`RemoveAllLoggers`)؛ همین بماند.
- **sms.ir:** `POST {BaseUrl}/v1/send/verify` با هدر `X-API-KEY` و بدنه‌ی `{mobile, templateId, parameters:[{name:"CODE", value}]}`؛ `status == 1` موفق.
- **fallback:** خطای اصلی (`SmsDeliveryException` یا timeout) ← provider دوم؛ شکست هر دو ← exception تا outbox دوباره تلاش کند.
- **نشان:** هدر `Api-Key`؛ `GET /v5/reverse?lat&lng`؛ `GET /v1/distance-matrix?type=car|motorcycle&origins=lat,lng|..&destinations=..`.
- **بلد:** هدر `Authorization: Bearer`؛ reverse با `?location=lng,lat` (ترتیب برعکس نشان — تست این را می‌سنجد).
- خطاها: `MAPS_UNAVAILABLE`، `ADDRESS_NOT_FOUND`، `MAPS_TOO_MANY_POINTS`. `Maps__Enabled=false` پیش‌فرض است.

### گیرها
- `dotnet build` هر بار فقط یک پروژه/solution می‌گیرد (MSB1008).
- EF: `dotnet ef migrations add <Name> -p <Infra> -s src/Bootstrapper/Dokoon.Api -c <Ctx> -o Persistence/Migrations`.
- در `DidNotReceiveWithAnyArgs` توکن `default` ندهید (xUnit1051)؛ `Arg.Any<CancellationToken>()`.
- نام نوعی که با `Permission` تمام شود CA1711 می‌دهد.
- اعضای public بدون XML doc ← CS1591/CS1573.
- ارقام فارسی در heredoc: بعد از نوشتن `bash scripts/verify-repo.sh`؛ پروژه‌ی یکپارچه `Microsoft.Extensions.Time.Testing` ندارد (`FixedClock` محلی).
- `dotnet format` قبل از commit (ENDOFLINE/IMPORTS).

### Rulings (هنگام تست‌نویسی)
- Exception approved by the owner: Hangfire (LGPL v3), used unmodified from NuGet.
- ارائه‌دهنده‌ی پیامک: کاوه‌نگار (اصلی) و sms.ir (fallback) به انتخاب مالک؛ `Fake` فقط توسعه/تست.
- آداپتورهای نقشه (نشان/بلد) با اینکه متن بالای این سند آن‌ها را خارج از E3 می‌دانست، به درخواست مالک در E3 آمدند (برانچ ۸). Contract در `Geo.Contracts/Maps.cs`؛ فراخوانی از ماژول‌های دیگر فقط از همین interfaceها.
- challengeهای OTP ادمین در همان `otp_challenges` مشترک‌اند (به audience بسته نیستند)؛ عامل دوم ادمین رمز عبور است.
- ادمین اول از env (`Admin__BootstrapPhone`/`Admin__BootstrapPassword`)؛ ادمین‌های بعدی بعد از اولین ورود با setup token (۱۰ دقیقه) رمز می‌گذارند. hash رمز: PBKDF2-SHA256، ۶۰۰٬۰۰۰ دور، قالب `v1$iter$salt$hash`، مقایسه‌ی زمان-ثابت.
- تغییر رمز ادمین همه‌ی نشست‌های دیگرش را باطل می‌کند (`RevokeAllForUserExceptAsync`).
- مسیرهای ناشناس مجاز در `AuthorizationGuardRailTests`/`AnonymousAllowListTests` فهرست صریح دارند؛ هر مسیر ناشناس تازه باید آگاهانه به آن فهرست اضافه شود.

### قالب پیامک برای تکمیل خودکار OTP (KAN-5)

متن پیامک در پنل ارائه‌دهنده ثبت و تأیید می‌شود. بک‌اند کد را با رقم‌های ASCII می‌فرستد. برای نسخهٔ Android، مقدار `Identity__Sms__AndroidAppHash` هش ۱۱کاراکتری همان بسته و گواهی امضای انتشار است. قالب باید کد را در خط اول و هش را در آخرین خط، بدون متن یا فاصلهٔ اضافه، قرار دهد. برای حالت بدون هش، قالبی انتخاب کنید که خط دوم را ندارد.

کاوه‌نگار از نگارش `%token` و `%token2` استفاده می‌کند.

```text
کد ورود دکون: %token
%token2
```

در پنل sms.ir، نام پارامتر دوم باید با `Identity__SmsIr__AppHashParameterName` یکی باشد. مقدار پیش‌فرض `APPHASH` است.

```text
کد ورود دکون: #CODE#
#APPHASH#
```

- Android در فرانت از SMS Retriever استفاده می‌کند. هش امضای debug با release فرق دارد. برای انتشار در Google Play از گواهی Play App Signing استفاده کنید. پیام نهایی باید حداکثر ۱۴۰ بایت باشد.
- iOS در فیلد ورود رمز از `textContentType = .oneTimeCode`، در وب از `autocomplete="one-time-code"` یا در Flutter از `AutofillHints.oneTimeCode` استفاده می‌کند.
- کاوه‌نگار برای `token2` فاصله را مجاز نمی‌داند و سقف ۱۰۰ کاراکتر دارد. بک‌اند `+` و `/` را در query به `%2B` و `%2F` تبدیل می‌کند. sms.ir پارامترها را به‌شکل رشته در بدنهٔ JSON می‌گیرد و مقدار پس از خواندن JSON همان هش اصلی است. مستندات عمومی، پذیرش این دو کاراکتر را برای همهٔ قالب‌های تأییدشده تضمین نمی‌کنند. قالب واقعی را در هر پنل با هش انتشار آزمایش کنید. [کاوه‌نگار](https://kavenegar.com/rest.html) · [راهنمای رسمی sms.ir](https://github.com/IPeCompany/SmsPanelV2.DotNet#verify-send) · [Android SMS Retriever](https://developers.google.com/identity/sms-retriever/verify)

### ثبت اجرا در ۲۰۲۶-۱۲-۰۷

- نقطهٔ اجرای یکپارچهٔ بک‌اند، برانچ محلی `feature/KAN-7-map-providers` است. جدول ابتدای بخش ۷ commitهای مرحلهٔ تست قرمز را ثبت کرده است. برانچ‌های پایین‌تر تاریخچهٔ مرحله‌ای پیاده‌سازی را نگه می‌دارند.
- درخواست OTP ابتدا چالش و رویداد را با هم commit می‌کند. Outbox فقط شناسهٔ رویداد را در Hangfire ثبت می‌کند. Hangfire روی PostgreSQL حداکثر سه بار با فاصله‌های ۵، ۱۰ و ۲۰ ثانیه تلاش مجدد می‌کند. هر اجرا اعتبار چالش را دوباره می‌سنجد و بعد از موفقیت یا بی‌اعتبارشدن چالش، payload پاک می‌شود. اگر پاسخ ارائه‌دهنده پس از پذیرش پیامک از دست برود، امکان ارسال تکراری در ارائه‌دهنده وجود دارد.
- ایمیج migrations ساختار Hangfire را با نقش migrations و از طریق `--install-otp-jobs` نصب می‌کند. برای اجرای خارج از Compose همان دستور را با `Database__MigrationConnectionString` اجرا کنید. نقش API به مجوز اجرای DDL نیاز ندارد.
- برنامه از `DataProtection__KeyRingPath` پشتیبانی می‌کند. Compose کلیدها را در volume نگه می‌دارد. در استقرار چندنمونه‌ای مسیر کلیدها باید برای همهٔ نمونه‌ها مشترک باشد.
- تست‌های قرارداد ارائه‌دهنده‌ها با پاسخ‌های شبیه‌سازی‌شده اجرا می‌شوند. قالب نشان و بلد از مستندات ثبت‌شده در پلن E2 گرفته شد.
- تغییرات T8 در برانچ محلی فرانت `feature/e3-api-contract` قرار دارند. پس از انتشار و مرج فرانت، `contracts/contracts.lock` در PR مستقل به commit مرج ارتقا می‌یابد.
