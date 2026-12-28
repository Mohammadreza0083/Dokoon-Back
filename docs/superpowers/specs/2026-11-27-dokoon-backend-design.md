# طراحی بک‌اند دکون (Dokoon Backend Design)

> تاریخ: ۲۰۲۶-۱۱-۲۷ · وضعیت: پیش‌نویس برای تأیید مالک
> مرجع‌ها (در مخزن فرانتند): `contract/dokoon-openapi.yaml` (مشتری)، `restaurant/dokoon-restaurant-openapi.yaml`، `courier/dokoon-courier-openapi.yaml`، `docs/dokoon-backend-brief.md`، `.cloud/decisions.md`.
> زبان: سندها فارسی؛ کد، کامنت، نام‌ها و پیام کامیت انگلیسی.

## ۱. هدف و چرایی
یک سرور واحد که سه اپ موجود (مشتری، رستوران، پیک) و یک پنل ادمین مرکزی را به هم وصل کند. فرانتند سه اپ از قبل روی mock و قرارداد OpenAPI ساخته شده؛ بک‌اند باید همان قرارداد را دقیق پیاده کند تا فرانت بدون تغییر از mock به سرور واقعی برود.

**موفقیت یعنی:** سفارش واقعی از اپ مشتری ثبت شود، رستوران آن را زنده ببیند و بپذیرد، پیک (مستقل یا عضو ناوگان) آن را بگیرد و تحویل دهد، پول (آنلاین یا نقدی) درست ثبت شود، و ادمین همه را کنترل کند.

## ۲. اهداف، غیرهدف‌ها، ضدهدف‌ها
- **اهداف:** پیاده‌سازی کامل سه قرارداد موجود؛ نوشتن قرارداد ادمین و ناوگان؛ کد قابل توسعه و نگهداری؛ امنیت طبق baseline مالک.
- **غیرهدف (فعلاً):** کیف پول، نقشه‌ی زنده‌ی پیک برای مشتری، میکروسرویس، اپ iOS بومی.
- **ضدهدف (شکست حتی اگر کار کند):** کلید یا راز در کد/ایمیج/لاگ؛ دسترسی یک کاربر به داده‌ی دیگری (IDOR)؛ تصمیم‌گیری بی‌صدا درباره‌ی موارد «تصمیم لازم»؛ انحراف از قرارداد بدون PR روی قرارداد.

## ۳. تصمیم‌های گرفته‌شده با مالک (۲۰۲۶-۱۱-۲۷)
| # | تصمیم |
|---|---|
| BD-01 | زبان C#، .NET 10 (LTS)، ASP.NET Core Minimal API. |
| BD-02 | معماری Modular Monolith؛ داخل هر ماژول DDD (Domain / Application / Infrastructure / Endpoints / Contracts). |
| BD-03 | PostgreSQL (+PostGIS) با EF Core و migration. |
| BD-04 | TDD: تست قبل از کد برای هر تسک. |
| BD-05 | DTO برای همه‌ی ورودی/خروجی؛ نگاشت با **Mapperly** (نه AutoMapper، چون پولی شده). |
| BD-06 | مستندات API با **Scalar**؛ schema، مثال و XML comment برای هر endpoint. |
| BD-07 | لاگ با **Serilog** ← **Loki** ← **Grafana**. |
| BD-08 | تست بنچمارک **k6** برای هر endpoint. |
| BD-09 | کلیدها فقط از env/secret store؛ gitleaks قبل از هر push و در CI. |
| BD-10 | تسک‌بندی و اپیک‌بندی در Jira (پروژه‌ی KAN) قبل از کد. |
| BD-11 | Docker؛ CI/CD با GitHub Actions؛ Conventional Commits؛ برانچ و worktree برای هر تسک. |
| BD-12 | احراز هویت با **توکن مات (opaque)**، نه JWT. ورود همه با موبایل + کد پیامکی. |
| BD-13 | **یک پنل ادمین مرکزی** (`admin.loghmechiapp.ir`). فعلاً یک ادمین، ولی هر قابلیت پشت یک permission جدا. |
| BD-14 | پیک سه حالت دارد: **ناوگان تاکسی**، **تیم موتوری با مدیر**، **پیک مستقل**. حالت ۱ و ۲ = مفهوم «ناوگان (Fleet)» با مدیر. |
| BD-15 | راننده‌های ناوگان با **موبایل + کد** وارد می‌شوند (نه نام کاربری/رمز)؛ مدیر ناوگان فقط شماره‌ی آن‌ها را ثبت می‌کند. |
| BD-16 | فیلتر خودکار کامنت با فهرست کلمات ممنوع که ادمین تعریف می‌کند (جزئیات در بخش ۹). |
| BD-17 | همه‌ی پیشنهادهای ارائه‌شده در گفت‌وگوی ۲۰۲۶-۱۱-۲۷ پذیرفته شد (این سند). |

## ۴. رویکردهای بررسی‌شده
| رویکرد | مزیت | هزینه | نتیجه |
|---|---|---|---|
| **Modular Monolith + DDD** | یک deploy، تراکنش ساده، مرز ماژول‌ها برای جداسازی بعدی | نیاز به نظم در مرزها (تست معماری) | **انتخاب مالک** |
| میکروسرویس | مقیاس مستقل | پیچیدگی عملیاتی زیاد برای تیم کوچک و فاز ۱ | رد |
| Monolith لایه‌ای ساده (Clean Architecture یکپارچه) | شروع سریع‌تر | با رشد ۴ اپ، درهم‌تنیدگی | رد |

احراز هویت: توکن مات (انتخاب) در برابر JWT ۱۵ دقیقه‌ای — توکن مات ابطال فوری دارد (بن کاربر، تعلیق پیک) و با baseline امنیتی مالک (قانون ۱۵) هم‌خوان است؛ هزینه‌اش یک lookup در Redis برای هر درخواست است.

## ۵. ساختار راه‌حل
```
backend/
  src/
    Bootstrapper/Dokoon.Api/            # host: composition root, middleware, Scalar, Serilog
    BuildingBlocks/
      Dokoon.SharedKernel/              # Entity, AggregateRoot, ValueObject, DomainEvent, Result/Error, Money, PhoneNumber
      Dokoon.BuildingBlocks.Application/ # Mediator pipeline behaviors (validation, logging, transaction), paging, ICurrentUser
      Dokoon.BuildingBlocks.Infrastructure/ # EF conventions, Outbox/Inbox, idempotency, Redis, clock
      Dokoon.BuildingBlocks.Web/        # endpoint conventions, ProblemDetails → contract error, security headers, rate-limit policies
    Modules/<Name>/
      Dokoon.Modules.<Name>.Domain/
      Dokoon.Modules.<Name>.Application/
      Dokoon.Modules.<Name>.Infrastructure/
      Dokoon.Modules.<Name>.Endpoints/
      Dokoon.Modules.<Name>.Contracts/  # integration events + public query interfaces (the only thing other modules may reference)
  tests/
    Dokoon.ArchitectureTests/
    Modules/<Name>/{Domain.Tests, Application.Tests, Integration.Tests}
    Dokoon.ContractTests/               # responses validated against the OpenAPI files
  perf/k6/                              # one script per endpoint + shared helpers
  deploy/                               # docker-compose, grafana dashboards, loki config
  docs/
```

### ماژول‌ها (Bounded Contexts)
| ماژول | مسئولیت |
|---|---|
| **Identity** | OTP، نشست‌های مات برای ۵ مخاطب (customer, restaurant, courier, fleet-manager, admin)، ابطال، permissionهای ادمین، TOTP ادمین |
| **Customers** | پروفایل، تنظیمات، دستگاه‌ها، دعوت، آدرس‌ها، علاقه‌مندی‌ها، بن کاربر |
| **Geo** | شهرها، محدوده‌ی سرویس (PostGIS)، zone-check، هزینه‌ی ارسال |
| **Catalog** | رستوران، ساعت کاری، باز/بسته، etaMin/Max، دسته، غذا، گروه گزینه، تخفیف غذا (D-131)، وضعیت عکس، جستجو، خانه |
| **Onboarding** | ثبت‌نام و مدارک رستوران و پیک، انواع مدرک data-driven، ناوگان و مدیر آن، تغییر شبا |
| **Ordering** | quote، سفارش، ماشین وضعیت، snapshot، رویداد سفارش، لغو، گزارش، امتیاز، سفارش مجدد |
| **Dispatch** | آنلاین/آفلاین پیک، موقعیت، پیشنهاد، پذیرش اتمیک، مراحل تحویل، وجه نقد دریافتی |
| **Payments** | `PaymentProvider` (زیبال/زرین‌پال)، callback و verify، بازپرداخت، مصالحه |
| **Finance** | کمیسیون، تسویه‌ی رستوران/پیک/ناوگان، درآمد پیک، صورت‌حساب |
| **Promotions** | کد تخفیف، کمپین، بنر |
| **Reviews** | نظر غذا، صف بررسی، فیلتر خودکار، حذف |
| **Notifications** | اعلان درون‌اپ، `PushProvider`، `SmsProvider`، Web Push، کانال‌های بلادرنگ (WebSocket/SSE) |
| **Content & Support** | محتوا (درباره/قوانین/FAQ)، app config، فهرست‌های data-driven، پیام پشتیبانی، درخواست همکاری |
| **Media** | آپلود، ذخیره‌ی S3-سازگار، بازپردازش تصویر و حذف EXIF |
| **Audit** (در BuildingBlocks) | لاگ حسابرسی عملیات مالی و ادمین |

ادمین ماژول دامنه‌ای جدا ندارد: endpointهای `/admin/*` هر ماژول، use caseهای همان ماژول را با permission ادمین صدا می‌زنند.

### قواعد مرز ماژول‌ها
- هر ماژول schema جدای Postgres و DbContext جدا دارد؛ هیچ FK یا join بین schemaها.
- ماژول‌ها فقط به `*.Contracts` همدیگر ارجاع می‌دهند. ارتباط: integration event از طریق Outbox (هم‌زمانی نهایی) یا interface کوئری عمومی (خواندن هم‌زمان).
- تست معماری (ArchUnitNET یا NetArchTest) این قواعد را در CI می‌شکند.

## ۶. الگوهای داخل ماژول
- **Domain:** aggregateها با invariant داخلی (مثال: `Order` فقط انتقال‌های مجاز ماشین وضعیت را می‌پذیرد). value objectها: `Money` (long تومان، بدون اعشار)، `PhoneNumber` (نرمال‌سازی ارقام فارسی/عربی)، `Sheba`، `GeoPoint`، `NationalId`. رویداد دامنه برای هر تغییر مهم.
- **Application:** CQRS سبک با کتابخانه‌ی **Mediator** (source-generated، MIT) — مجوز قبل از نصب بررسی می‌شود. **FluentValidation** برای هر command/query. خطاهای کسب‌وکار با `Result<T>` برمی‌گردند، نه exception.
- **Endpoint لاغر (دستور مالک ۲۰۲۶-۱۱-۲۸):** endpoint فقط DTO را bind می‌کند، یک command/query را با mediator می‌فرستد و `Result` را به HTTP نگاشت می‌کند؛ منطق، دسترسی داده و اعتبارسنجی فقط در handler/validator. تست معماری آن را اجبار می‌کند.
- **Endpoints:** Minimal API، گروه‌بندی بر اساس سطح (`/` مشتری، `/r` رستوران، `/c` پیک، `/f` مدیر ناوگان، `/admin`)، با پیشوند و مسیر دقیقاً مطابق قرارداد. هر endpoint: policy صریح، validator، rate-limit policy، `Produces` برای 401/403/429 و خطاها، XML summary و مثال.
- **DTO:** request/response جدا؛ entity هرگز از لایه‌ی Application بیرون نمی‌رود؛ نگاشت با Mapperly.
- **خطا:** ProblemDetails با بدنه‌ی سازگار با قرارداد `{code, message(فارسی), details}`؛ کدها: `OTP_INVALID, RATE_LIMITED, OUT_OF_ZONE, RESTAURANT_CLOSED, PRICE_CHANGED, ITEM_UNAVAILABLE, MIN_ORDER, PROMO_INVALID, CANCEL_NOT_ALLOWED, UNAUTHORIZED, FORBIDDEN, NOT_FOUND, SERVER_ERROR` و کدهای قرارداد رستوران/پیک.

## ۷. داده و EF Core
- PostgreSQL 17 + PostGIS؛ Npgsql + NetTopologySuite.
- شناسه‌ها: ULID/UUIDv7 رشته‌ای مات؛ زمان‌ها UTC (`timestamptz`)؛ نام‌گذاری snake_case.
- snapshot قیمت/عنوان/آدرس در سفارش.
- هم‌زمانی: `xmin` برای optimistic concurrency؛ پذیرش پیشنهاد پیک و verify پرداخت با قفل/شرط اتمیک.
- جدول `idempotency_keys` برای `POST /orders` و پرداخت.
- Outbox/Inbox برای رویدادهای بین ماژولی.
- **migration:** هر ماژول migrationهای خودش؛ اجرا به‌صورت EF bundle در مرحله‌ی جدا (نه هنگام بالا آمدن اپ) با role مالک؛ اپ با role محدود (فقط DML). TLS در production، پشتیبان رمزنگاری‌شده.

## ۸. احراز هویت و دسترسی
- OTP: ۴ رقم، اعتبار ۲ دقیقه، حداکثر ۵ تلاش، hash با salt مخصوص هر کد، مقایسه‌ی زمان-ثابت، محدودیت نرخ روی شماره/IP/دستگاه. کد ۱۲۳۴ فقط در dev/staging. `SmsProvider` با پیاده‌سازی fake و یک ارائه‌دهنده‌ی واقعی (تصمیم لازم).
- نشست: access token مات کوتاه‌عمر + refresh token چرخشی با تشخیص استفاده‌ی مجدد؛ ذخیره فقط keyed hash (HMAC)؛ کش در Redis؛ ابطال فوری.
- انتقال: اپ اندروید ← `Authorization: Bearer`؛ وب (پنل رستوران، PWA پیک، ادمین، پنل ناوگان) ← کوکی `__Host-` با `HttpOnly; Secure; SameSite` + CSRF. شکل `accessToken/refreshToken` در قرارداد ثابت می‌ماند؛ فقط `bearerFormat: JWT` در YAML اصلاح می‌شود (PR روی قرارداد).
- ادمین: OTP + TOTP؛ permission برای هر قابلیت؛ deny-by-default در لایه‌ی HTTP و Application؛ لاگ حسابرسی هر عمل.
- بن کاربر / تعلیق پیک یا رستوران ← ابطال همه‌ی نشست‌ها در همان لحظه.
- پیک: اطلاعات تماس و آدرس دقیق مشتری فقط پس از پذیرش و تا تحویل.

## ۹. قابلیت‌های ادمین (پذیرفته‌شده)
⭐ = نسخه‌ی اول
- **کاربران:** ⭐ جستجو، سفارش‌ها، بن/رفع بن با دلیل و مدت، درخواست حذف حساب.
- **رستوران‌ها:** ⭐ تأیید ثبت‌نام و مدارک، ⭐ صف تأیید عکس غذا، ⭐ تعلیق/حذف نرم، ⭐ بستن اجباری، ⭐ کمیسیون هر رستوران، ⭐ بررسی تغییر شبا، ⭐ حذف کامنت‌ها.
- **پیک‌ها و ناوگان‌ها:** ⭐ ساخت ناوگان و حساب مدیر آن، ⭐ تأیید پیک مستقل و مدارک، ⭐ تعلیق، هشدار انقضای مدرک.
- **سفارش‌ها:** ⭐ جستجو و تایم‌لاین، ⭐ سفارش‌های گیرکرده، ⭐ لغو + بازپرداخت، ⭐ رسیدگی به گزارش‌ها، تخصیص دستی پیک.
- **کامنت‌ها:** ⭐ صف تأیید، تأیید/رد/حذف، ⭐ فهرست کلمات ممنوع.
  فیلتر خودکار: متن پیش از مقایسه نرمال می‌شود (ی/ي، ک/ك، نیم‌فاصله و کاراکترهای نامرئی، فاصله‌ی بین حروف، حروف تکراری، ارقام). شامل کلمه‌ی ممنوع، شماره‌ی تلفن یا لینک ← رد خودکار با ثبت دلیل. اختیاری (کلید در تنظیمات): کامنت تمیز از کاربری که سفارش تحویل‌شده دارد ← تأیید خودکار؛ بقیه ← صف.
- **مالی:** پرداخت‌ها، بازپرداخت، مصالحه، تسویه‌ی رستوران/پیک/ناوگان، نقد در دست پیک‌ها.
- **تخفیف و کمپین:** کد تخفیف، کمپین، بنر خانه.
- **شهر و محدوده:** ⭐ شهر، رسم محدوده، هزینه‌ی ارسال.
- **محتوا و تنظیمات:** ⭐ درباره/قوانین/FAQ، ⭐ فهرست‌های data-driven (انواع مدرک، دلایل رد)، ⭐ `app/config` (نقشه‌ها، حداقل نسخه).
- **پشتیبانی:** صندوق پیام‌ها، درخواست‌های همکاری.
- **اعلان گروهی:** پوش/پیامک به یک گروه.
- **امنیت:** ⭐ لاگ حسابرسی، ⭐ TOTP.

## ۱۰. ناوگان پیک (Fleet)
- `Fleet(id, name, type: taxi|motor_team, managerUserId, status, sheba?)`؛ پیک مستقل = `Courier.fleetId = null`.
- ادمین ناوگان و مدیرش را می‌سازد. مدیر ناوگان (سطح `/f`): افزودن راننده با شماره‌ی موبایل، فعال/غیرفعال، دیدن تحویل‌ها و خلاصه‌ی مالی راننده‌هایش.
- راننده‌ی ناوگان با همان اپ پیک و همان OTP وارد می‌شود؛ ثبت‌نام و مدارک برای او توسط ناوگان پوشش داده می‌شود (کدام مدارک لازم است: تصمیم لازم).
- تسویه‌ی پیک عضو ناوگان به ناوگان می‌رود؛ پیک مستقل به خودش (قاعده‌ی مالی: تصمیم لازم).
- **اثر روی فرانت:** قرارداد پیک باید حالت ناوگان را بپوشاند و پنل مدیر ناوگان فرانت ندارد. قرارداد `/f` را بک‌اند می‌نویسد و برای فرانت PR می‌دهد.

## ۱۱. بلادرنگ
- رستوران: WebSocket با `POST /r/stream/ticket` (بلیت کوتاه‌عمر یک‌بار مصرف).
- پیک: WebSocket برای `offer.created` و تغییر سفارش فعال (کلاینت مشترک `liveClient`).
- مشتری: SSE روی `/orders/{id}/events`؛ جایگزین poll.
- backplane: Redis pub/sub برای چند instance.

## ۱۲. امنیت (baseline مالک)
بدون راز در کد؛ `.env` در gitignore، `.env.example` فقط placeholder؛ تنظیمات در شروع اعتبارسنجی و fail-closed. HTTPS + HSTS، هدرهای امنیتی (CSP, frame-ancestors, nosniff, Referrer-Policy, Permissions-Policy)، CORS با فهرست صریح (`loghmechiapp.ir`, `panel.`, `courier.`, `admin.`)، rate limit روی OTP/ورود/کد تخفیف/نظر/درخواست همکاری/عمومی، آپلود ≤۵MB با بازپردازش، لاگ رویدادهای مشکوک بدون داده‌ی حساس، کوئری پارامتری، Scalar پشت ادمین در production. تست‌های guard-rail (هر request validator دارد؛ هر endpoint ادمین policy دارد؛ هدر/CORS/rate-limit). gitleaks در pre-push و CI؛ `dotnet list package --vulnerable --include-transitive` در CI.

## ۱۳. مشاهده‌پذیری
Serilog با message template، enricherهای CorrelationId/RequestId/Module/UserId (hash)، ماسک موبایل و آدرس، sink به Loki. Grafana با داشبورد خطا، تأخیر و پرداخت؛ هشدار روی خطای پرداخت. health check برای DB/Redis/Storage.

## ۱۴. کیفیت و تست
- **Definition of Done هر تسک:** تست‌ها اول نوشته شده و سبز؛ پوشش منطق دامنه؛ تست یکپارچه با Testcontainers (Postgres/Redis واقعی)؛ تست قرارداد برای endpointهای تسک؛ اسکریپت k6 با آستانه‌ی p95 (پیش‌فرض پیشنهادی: خواندن ≤۲۰۰ms، نوشتن ≤۴۰۰ms روی staging — قابل تنظیم)؛ مستند Scalar کامل (summary، توضیح، schema، مثال، کدهای خطا)؛ لاگ ساختاریافته؛ بدون هشدار build؛ PR جدا.
- ابزار: xUnit v3، Shouldly یا FluentAssertions (مجوز بررسی می‌شود)، NSubstitute، Testcontainers، Bogus.
- قرارداد: تست پاسخ‌ها در برابر YAMLها + `oasdiff` بین خروجی OpenAPI کد و قرارداد در CI.

## ۱۵. Git، Docker، CI/CD
- مخزن جدا: `Dokoon App/backend`. برانچ اصلی `main` محافظت‌شده. هر تسک: برانچ `feature/KAN-xxx-short-name` در worktree جدا (`.worktrees/`، در gitignore)، PR جدا، توقف برای بازبینی مالک (مثل D-105).
- Conventional Commits: `feat(ordering): add cash order placement (KAN-xxx)`.
- قرارداد: مخزن فرانت منبع حقیقت است؛ CI بک‌اند فایل‌های قرارداد را از commit مشخص فرانت می‌گیرد (پیشنهاد؛ جایگزین: submodule).
- Docker: Dockerfile چندمرحله‌ای، ایمیج chiseled، کاربر غیر root، بدون راز در لایه‌ها. `docker-compose`: api, postgis, redis, storage (SeaweedFS، S3-سازگار؛ جایگزین MinIO به تصمیم مالک ۲۰۲۶-۱۱-۲۸), loki, grafana؛ پورت DB منتشر نمی‌شود. `.dockerignore` و `.gitignore`.
- GitHub Actions: restore/build/format check، تست واحد/یکپارچه/معماری/قرارداد، gitleaks (کل تاریخچه)، اسکن پکیج، build و push ایمیج؛ merge به `main` ← staging؛ production با تأیید دستی. deploy روی سرور ایرانی با self-hosted runner داخل ایران (ریسک تحریم GitHub).

## ۱۶. تصمیم‌های باز (بک‌اند فقط interface/placeholder می‌سازد)
میزبانی و ابر داخلی · ارائه‌دهنده‌ی پیامک · پوش در ایران · درگاه (زیبال/زرین‌پال) · شرایط نقشه (نشان/بلد) · سیاست لغو/بازپرداخت · مهلت پذیرش رستوران · الگوریتم تخصیص پیک (پیشنهاد/خودکار/دستی) · قاعده‌ی تسویه‌ی نقدی · محدودیت ثبت نظر · پاداش دعوت · مدت نگهداری داده‌ی حذف‌شده · دسترسی مهمان · مدارک لازم راننده‌ی ناوگان · تسویه‌ی ناوگان · D-49..D-51، D-54 فرانت.

## ۱۷. ترتیب ساخت
پایه ← Identity ← Geo/Content/Media ← Customers/Catalog/Onboarding ← Ordering (نقدی) + بلادرنگ رستوران ← Dispatch ← Payments ← Promotions/Reviews/Notifications ← Finance/Support ← Admin و ناوگان ← انتشار. جزئیات: `docs/TASKS-BACKEND.md`.

## ۱۸. آنچه به سازنده سپرده شده
انتخاب نهایی بین ArchUnitNET/NetArchTest، Shouldly/FluentAssertions، Wolverine/Outbox دست‌ساز (با بررسی مجوز)، طراحی دقیق جدول‌ها داخل هر ماژول، و آستانه‌های k6 هر endpoint (با گزارش به مالک).
