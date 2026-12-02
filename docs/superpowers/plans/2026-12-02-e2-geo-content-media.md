# E2 جغرافیا، محتوا و رسانه (Geo, Content, Media) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: superpowers:executing-plans (یا subagent-driven-development). قدم‌ها با `- [ ]` علامت می‌خورند. **قبل از هر چیز `CLAUDE.md` و اسکیل `dotnet-security` را بخوانید.**

**Goal:** سه ماژول تازه (Epic E2 = KAN-6، تسک‌های B-16..B-18): شهرها و محدوده‌ی سرویس با PostGIS، محتوای عمومی و فهرست‌های data-driven، و آپلود امن تصویر روی ذخیره‌ی S3-سازگار (SeaweedFS).

**Architecture:** سه ماژول جدا، هر کدام با schema و `DbContext` خودش (`geo`، `content`، `media`)، ساخته‌شده با `dotnet new dokoon-module`. CQRS با `Mediator`؛ endpointها لاغر (bind ← یک `Send` ← `ToHttpResult`). هیچ داده‌ی فارسی در کد یا migration نیست: متن‌ها و شهرها را ادمین (B-56) وارد می‌کند؛ تست‌ها داده‌ی ASCII می‌سازند.

**Spec:** طراحی بخش ۵ (ماژول‌های Geo، Content & Support، Media) و ۷ · جدول E2 در `docs/TASKS-BACKEND.md` · قراردادها: `contracts/customer.yaml` (`/cities`، `/geo/zone-check`، `/app/config`، `/content/{key}`، `/support/info`، `/uploads`)، `contracts/restaurant.yaml` (`/r/doc-types`، `/r/reject-reasons`)، `contracts/courier.yaml` (`/c/doc-types`).

**نقطه‌ی شروع:** B-13 (KAN-29، PR پشته‌ای روی #13) هنوز مرج نشده؛ E2 روی آن پشته می‌شود. **تست‌های قرمز هر سه تسک نوشته شده‌اند** (هر تسک در برانچ خودش، پشته‌ای):

| تسک | Jira | برانچ | پایه | تست‌های قرمز |
|---|---|---|---|---|
| B-16 Geo | KAN-32 | `feature/KAN-32-geo` | `feature/KAN-29-auth-endpoints` | این سند + اسکلت Geo + تست‌ها |
| B-17 Content | KAN-33 | `feature/KAN-33-content` | `feature/KAN-32-geo` | اسکلت Content + تست‌ها |
| B-18 Media | KAN-34 | `feature/KAN-34-media` | `feature/KAN-33-content` | اسکلت Media + تست‌ها |

پشته‌ای چون هر سه `Program.cs`، `Dokoon.slnx`، `Dockerfile` و fixture مشترک HTTP را تغییر می‌دهند؛ موازی بودن آن‌ها در Jira سر جایش است ولی کد ترتیبی می‌رود تا تعارض نداشته باشد. پس از سبز شدن هر تسک، برانچ بعدی را روی آن rebase کنید (`git rebase feature/KAN-32-geo` روی برانچ KAN-33 و…).

## تحویل به اجراکننده (۲۰۲۶-۱۲-۰۲)

**وضعیت مخزن:**
- PRهای E1 پشته‌ای‌اند و به ترتیب مرج می‌شوند: #12 (B-11) ← #13 (B-12) ← #14 (B-13). هیچ‌کدام هنوز مرج نشده؛ مرج با مالک است.
- worktreeها: `.worktrees/KAN-32` (Geo)، `.worktrees/KAN-33` (Content)، `.worktrees/KAN-34` (Media). هر برانچ فقط یک commit قرمز روی برانچ قبلی دارد.
- تست‌های قرمز هر برانچ (بقیه‌ی تست‌ها سبزند):

| برانچ | قرمز تازه | کجا |
|---|---|---|
| KAN-32 | ۵۹ | `SharedKernel.Tests` (GeoPoint ۱۳)، `Geo.Tests` ۲۴، `Geo.IntegrationTests` ۸، `Api.IntegrationTests` ۹، `RepoTests` ۳، `ContractTests` ۲ |
| KAN-33 | ۶۴ | `Content.Tests` ۴۳، `Content.IntegrationTests` ۵، `Api.IntegrationTests` ۷، `Api.Tests` ۴ (policy مخاطب)، `RepoTests` ۳، `ContractTests` ۲ |
| KAN-34 | ۳۶ | `Media.Tests` ۲۴، `Media.IntegrationTests` ۳ (SeaweedFS واقعی)، `Api.IntegrationTests` ۶، `RepoTests` ۳ |

چند تست validator از همین حالا سبزند (validator خالی ورودی درست را می‌پذیرد)؛ همان تست‌ها با ورودی بد قرمزند.

**ترتیب کار:** KAN-32 را سبز کن ← pre-pr ← PR با پایه‌ی `feature/KAN-29-auth-endpoints` ← در `.worktrees/KAN-33`: `git rebase feature/KAN-32-geo` ← سبز ← PR با پایه‌ی KAN-32 ← همین برای KAN-34.

**چیزهایی که در این جلسه گیر داد (تکرار نکن):**
- ابزار Write دنباله‌ی `۴` را به حرف واقعی تبدیل می‌کند و `verify-repo.sh` شکست می‌خورد. برای فایل دارای escape از اسکریپت پایتون با رشته‌ی raw استفاده کن، یا بعدش `verify-repo.sh` را اجرا کن.
- پایتون روی ویندوز در حالت متن CRLF می‌نویسد ← `dotnet format` شکست می‌خورد. همیشه `newline="\n"`.
- heredoc طولانی در bash این محیط گاهی بی‌صدا شکست می‌خورد (`unexpected EOF`)؛ فایل‌های بزرگ را با Write یا اسکریپت پایتون بنویس.
- `pre-pr.sh` را وقتی build دیگری در همان worktree در جریان است اجرا نکن: نتیجه‌اش بی‌اعتبار است.
- hook پیش از push (gitleaks) هر رشته‌ی شبیه راز را رد می‌کند، حتی «synthetic». رازهای تست را در زمان اجرا بساز (`RandomNumberGenerator`)، مثل `SeaweedFixture.SecretKey`.
- چک فارسی حالا فایل‌های باینری را رد می‌کند (`git grep -I`)؛ fixtureهای تصویر باینری‌اند (`.gitattributes`).
- اجرای `dotnet test` برای پروژه‌ها با `bash scripts/test-projects.sh`؛ contract tests جدا و نیاز به `bash scripts/fetch-contracts.sh` دارد.
- fixture مشترک HTTP: `tests/Dokoon.Api.IntegrationTests/ApiStackFixture.cs` (به `ContractTests` لینک شده). ورود: `SignedInAsync("customer"|"restaurant")` با bearer، `CourierSignedInAsync()` با کوکی. migration هر ماژول تازه را در `MigrateAsync` آن اضافه کن (در KAN-33/34 اضافه شده).
- `GeoModule`/`ContentModule`/`MediaModule` هنوز در `Program.cs` نیستند؛ تا ثبت نشوند تست‌های HTTP ۴۰۴ می‌گیرند.
- قرارداد آپلود (`{id, url}`) فقط در تست HTTP بررسی شده؛ اگر خواستی، تست قرارداد inline هم اضافه کن.

## Review Focus (جاهایی که اشتباه گران است)
1. **ترتیب مختصات.** PostGIS و NetTopologySuite `(x=lng, y=lat)` هستند؛ قرارداد `{lat, lng}`. هر جا `new Point(lng, lat)`؛ SRID همیشه 4326. تست `A_point_inside_the_zone_is_found_with_lat_lng_in_the_right_order` جابه‌جایی را می‌گیرد (نقطه‌ی تست طوری انتخاب شده که با جابه‌جایی بیرون بیفتد).
2. **مرز محدوده.** `ST_Covers` (نقطه روی مرز = داخل)، نه `ST_Contains`. محدوده‌ی غیرفعال یا شهر غیرفعال هرگز جواب نمی‌دهد.
3. **آپلود = ورودی خصمانه.** نوع را از magic bytes تشخیص بده نه از `Content-Type` یا نام فایل؛ سقف ۵MB قبل از خواندن کامل (`RequestSizeLimit`)؛ سقف پیکسل (bomb)؛ **همیشه re-encode** (حذف EXIF/GPS و هر payload)؛ کلید ذخیره از شناسه‌ی سرور، **هرگز** از نام فایل کاربر (path traversal)؛ URL امضاشده با انقضا (قاعده‌ی ۱۶).
4. **IDOR در رسانه.** هر آپلود مالک دارد (`sub`)؛ ماژول‌های دیگر فقط با `IUploadQuery.GetOwnedAsync(uploadId, ownerId)` به آن دست می‌زنند.
5. **فهرست‌های data-driven مخاطب دارند.** `/r/doc-types` فقط با توکن رستوران، `/c/doc-types` فقط پیک (policy مخاطب؛ deny-by-default). توکن مشتری ← ۴۰۳.

## تصمیم‌های اجرا (این سند، پیش‌فرض تا نظر مالک)
- **`GeoPoint`** در `SharedKernel` (مثل `PhoneNumber`)، چون Customers (آدرس) و Catalog هم لازمش دارند: `Create(lat, lng)` با بازه‌ی معتبر و رد NaN/∞؛ خطای `GEO_INVALID` (۴۲۲).
- **`/geo/zone-check` احراز هویت می‌خواهد** چون قرارداد مشتری `security: []` ندارد (امنیت سراسری bearer). `/cities`، `/app/config`، `/content/{key}`، `/support/info` ناشناس‌اند (قرارداد `security: []`)، با budget `public`.
- **policyهای مخاطب** در `BuildingBlocks.Web.Security.AuthorizationPolicies`: `Customer`، `Restaurant`، `Courier` (claim `audience`). تست guard-rail: هر route زیر `/r/` policy رستوران و هر route زیر `/c/` policy پیک دارد، به‌جز `/r/auth/*` و `/c/auth/*`.
- **ارتباط بین ماژولی:** Geo یک interface عمومی در `Dokoon.Modules.Geo.Contracts` می‌دهد: `IServiceAreaQuery.CityAtAsync(GeoPoint)` (برای B-20 آدرس و B-32 quote). Media: `IUploadQuery.GetOwnedAsync(uploadId, ownerId)` در `Dokoon.Modules.Media.Contracts` (برای B-26 و B-28).
- **app config** در جدول تک‌ردیفی `content.app_config` (ستون JSON برای `features`)؛ اگر ردیف نباشد، پیش‌فرض‌های `ContentOptions` (`Content:AppConfig:*` در تنظیمات) برمی‌گردد. هیچ مقدار پیش‌فرض متنی فارسی نیست.
- **رسانه:** همه‌ی آپلودها **خصوصی** ذخیره می‌شوند و پاسخ `url` یک **URL امضاشده‌ی ۱۰ دقیقه‌ای** است. نمایش عمومی عکس غذا (CDN/باکت عمومی) تصمیم مالک است و در B-26 حل می‌شود.
- **پردازش تصویر:** **SkiaSharp** (مجوز MIT) — **ImageSharp نه** (مجوز Six Labors Split، برای تجاری پولی). re-encode: JPEG کیفیت ۸۵، PNG، WebP کیفیت ۸۰؛ بزرگ‌ترین ضلع حداکثر ۲۰۴۸ (کوچک‌سازی)، حداکثر ۴۰ مگاپیکسل ورودی. نسخه‌ی پکیج‌ها در `Directory.Packages.props`؛ `SkiaSharp.NativeAssets.Linux.NoDependencies` برای ایمیج chiseled.
- **ذخیره:** **AWSSDK.S3** (Apache-2.0) با `ForcePathStyle` روی SeaweedFS؛ کلید `uploads/{yyyy}/{MM}/{uploadId}.{ext}`. URL امضاشده با `Storage:PublicEndpoint` (آدرسی که کلاینت می‌بیند) ساخته می‌شود، نه endpoint داخلی `http://storage:8333`. تنظیم جدید در `.env.example` با `CHANGE_ME`.
- **rate-limit تازه:** `RateLimitPolicies.Upload` (پیش‌فرض ۲۰ در دقیقه).

## نقشه: نشان و بلد (تصمیم مالک ۲۰۲۶-۱۲-۰۲)
مالک: نقشه و API هر دو ارائه‌دهنده‌ی ایرانی **نشان** (`https://nli.neshan.org/docs/`) و **بلد** (`https://services.balad.ir/dashboard/docs`). در E2 فقط `app/config` به آن مربوط است (`maps: [neshan, balad]`، پیش‌فرض `neshan`). فراخوانی سمت سرور در تسک‌های بعدی است؛ خلاصه‌ی مستندات (خوانده‌شده ۲۰۲۶-۱۲-۰۲):

| | نشان | بلد |
|---|---|---|
| احراز هویت سرور | هدر `Api-Key` | هدر `Authorization: Bearer` با کلید **خصوصی**، محدود به IP سرور و سرویس‌ها؛ کلید عمومی فقط برای مرورگر (`api_key=`، محدود به Origin) |
| reverse geocoding | `GET https://api.neshan.org/v5/reverse?lat=&lng=` ← `formatted_address`، `city`، `neighbourhood`، `state` | `GET https://reverse-geocoding.services.balad.ir/v1/?location=<lng>,<lat>` ← `formatted_address` + `components[]` (`type`: city/neighborhood/road) |
| geocoding/جستجو | `geocoding/v1` (پارامتر `json`) | `search.services.balad.ir/v5/geocoding/`، `/v5/service/` |
| ماتریس فاصله | `GET https://api.neshan.org/v1/distance-matrix` (`origins`/`destinations` به‌صورت `lat,lng` با `|`؛ `type=motorcycle`) ← متر و ثانیه | ندارد (در مستندات نیست) |
| مسیریابی | `GET https://api.neshan.org/v4/direction` (`type=car|motorcycle`) | ندارد |
| خطا | ۴۰۰، ۴۷۰، ۴۸۰ کلید، ۴۸۱ سهمیه، ۴۸۲ نرخ، ۴۸۳/۴۸۴/۴۸۵ دامنه‌ی کلید، ۵۰۰ | ۴۰۰، ۴۰۱، ۴۰۳، ۴۲۹، ۵xx (خطا هزینه ندارد) |
| هزینه | اعتبار پیش‌پرداخت، اعتبار آزمایشی | سهمیه‌ی ماهانه‌ی رایگان برای هر API، سپس پلکانی |

**⚠ ترتیب مختصات:** نشان `lat,lng` می‌گیرد، بلد **`lng,lat`**. هر adapter باید از `GeoPoint` بخواند و تست واحدی داشته باشد که رشته‌ی دقیق query را بررسی کند.

**قاعده برای تسک‌های بعدی (پیش‌فرض تا نظر مالک):** interface عمومی در `Dokoon.Modules.Geo.Contracts` (مثلاً `IReverseGeocoder`، `IRouteMatrix`) با دو adapter در Infrastructure ماژول Geo، کلیدها فقط از env (`Maps__Neshan__ApiKey`، `Maps__Balad__ApiKey`؛ fail-closed وقتی ارائه‌دهنده فعال است)، `HttpClient` نام‌دار با timeout کوتاه و نگاشت خطای ارائه‌دهنده به `Error` (هرگز پاسخ خام ارائه‌دهنده به کلاینت نمی‌رود). کاربردها: B-20 آدرس (reverse geocoding برای پیشنهاد متن آدرس؛ تصمیم داخل/خارج محدوده همچنان با PostGIS خودمان)، B-32 quote (فاصله برای هزینه‌ی ارسال)، B-38 پیشنهاد پیک (فاصله‌ی موتور). **ماتریس فاصله و مسیریابی فقط نشان دارد**، پس بلد جایگزین آن نیست. کلید عمومی SDK کلاینت جزو قرارداد `app/config` نیست و اگر لازم شد، PR قرارداد فرانت.

## تصمیم‌های باز (از مالک بپرسید؛ تا آن موقع پیش‌فرض داخل پرانتز)
- **داده‌ی اولیه‌ی شهرها و محدوده‌ها** (هیچ؛ ادمین در B-56 یا اسکریپت SQL خارج از مخزن کد). برای dev یک فایل GeoJSON نمونه‌ی ASCII در `deploy/db/seed/` کافی است.
- **نمایش عمومی تصاویر** (همه خصوصی + URL امضاشده).
- **نقشه‌ی پیش‌فرض** در `app/config` (`neshan`؛ هر دو فعال‌اند، تصمیم مالک).
- **حداقل نسخه‌ی اپ** (`1.0.0`).
- **هزینه‌ی ارسال** در Geo (خارج از B-16؛ در B-32 quote).

---

### Task B-16 (KAN-32): شهرها و محدوده‌ی سرویس

**فایل‌ها (اسکلت موجود است؛ بدنه‌ها `NotImplementedException`):**
- SharedKernel: `GeoPoint.cs`
- Domain: `Cities/City.cs`، `Zones/ServiceZone.cs`، `GeoErrors.cs`
- Application: `Abstractions/IGeoReadStore.cs`، `GetCities/*`، `CheckZone/*`
- Contracts: `IServiceAreaQuery.cs`
- Infrastructure: `Persistence/GeoDbContext.cs` + configurationها، `GeoReadStore.cs`، `ServiceAreaQuery.cs`، `DependencyInjection.cs`
- Endpoints: `GeoModule.cs`، `GeoEndpoints.cs`، DTOها

**تست‌های قرمز (نوشته شده):**
- `tests/Dokoon.SharedKernel.Tests/GeoPointTests.cs`
- `tests/Modules/Geo/Dokoon.Modules.Geo.Tests` — دامنه (`CityTests`، `ServiceZoneTests`)، handler و validator (`GetCitiesQueryHandlerTests`، `CheckZoneQueryHandlerTests`)
- `tests/Modules/Geo/Dokoon.Modules.Geo.IntegrationTests/GeoPersistenceTests.cs` — PostGIS واقعی با role اپ
- `tests/Dokoon.Api.IntegrationTests/GeoEndpointTests.cs` — کل اپ (fixture مشترک `ApiStackFixture`)
- `tests/Dokoon.ContractTests/GeoContractTests.cs`
- `tests/Dokoon.RepoTests` — bundle داکر `GeoDbContext` و اسکریپت‌های k6

- [ ] **قدم ۱ — قرمز را ببینید:** `bash scripts/fetch-contracts.sh && dotnet build Dokoon.slnx && dotnet test --solution Dokoon.slnx` ← شکست فقط در تست‌های بالا.
- [ ] **قدم ۲ — `GeoPoint`:** `Create(double lat, double lng)`: NaN/∞ ← `GEO_INVALID`؛ `lat ∈ [-90, 90]`، `lng ∈ [-180, 180]`؛ record با برابری مقداری.
- [ ] **قدم ۳ — Domain:** `City.Create(name, center, sortOrder)` (نام خالی/بیش از ۱۰۰ ← `ArgumentException`)، `Activate/Deactivate`؛ `ServiceZone.Create(cityId, name, MultiPolygon area)`: SRID باید 4326، `IsValid` و نه خالی، وگرنه `ArgumentException`. NetTopologySuite در Domain مجاز است (تست معماری فقط EF/ASP.NET/Npgsql/Redis را منع می‌کند).
- [ ] **قدم ۴ — Application:** `GetCitiesQuery` ← `IGeoReadStore.ListActiveCitiesAsync` ← `CityDto(Id, Name, LatLngDto Center)` به ترتیب `SortOrder` سپس `Name`. `CheckZoneQuery(lat, lng)` ← `GeoPoint.Create` ← `FindCityAtAsync` ← `ZoneCheckDto(InZone, CityId?)`. validator: بازه‌ها.
- [ ] **قدم ۵ — Persistence:** schema `geo`؛ جدول `cities` (`center geography(Point,4326)` یا `geometry`؛ یکی را انتخاب و در Rulings ثبت کنید) و `service_zones` (`area geometry(MultiPolygon,4326)`، ایندکس GIST). migration `Geo_Initial` (اول `CREATE EXTENSION IF NOT EXISTS postgis` را در `roles.sql`/init بررسی کنید؛ role اپ نباید extension بسازد). `GeoReadStore.FindCityAtAsync`: `ST_Covers(area, point)` روی محدوده‌ی فعال شهر فعال، با `OrderBy(city.SortOrder)` برای هم‌پوشانی.
- [ ] **قدم ۶ — Endpoints:** `GET /v1/cities` (AllowAnonymous، budget `public`)، `GET /v1/geo/zone-check?lat=&lng=` (احراز هویت، budget general). Summary، description، `Produces`؛ ۴۲۲ برای مختصات بد.
- [ ] **قدم ۷ — سیم‌کشی:** `GeoModule` به `modules` در `Program.cs`، اسمبلی Application به `AddDokoonApplication`، bundle `efbundle-geo` در Dockerfile (هر دو مرحله و ENTRYPOINT)، fixture مشترک migration Geo را اجرا کند، k6: `perf/k6/geo/cities.js` و `zone-check.js`.
- [ ] **قدم ۸ — تأیید:** `bash scripts/pre-pr.sh --image` صفر شکست؛ PR؛ `gh pr checks` سبز. کامیت: `feat(geo): add cities, service zones and zone check (KAN-32)`.

**وضعیت: پیاده‌سازی شد (۲۰۲۶-۱۲-۰۲).** تصمیم‌های اجرا (Rulings):
- **`geometry` نه `geography`:** `cities.center` = `geometry(Point,4326)`، `service_zones.area` = `geometry(MultiPolygon,4326)` با ایندکس GIST. محدوده‌ها کوچک‌اند و `ST_Covers` مسطح روی 4326 همان جواب را می‌دهد؛ اگر روزی فاصله‌ی متری لازم شد (پیشنهاد پیک B-38)، آنجا cast به geography.
- **FK بین `service_zones.city_id` و `cities`:** هر دو در schema `geo`اند؛ قاعده‌ی «بدون FK» بین schemaهاست.
- **هم‌پوشانی:** کمترین `SortOrder`، سپس نام.
- **`/geo/zone-check`** احراز هویت می‌خواهد (قرارداد `security: []` ندارد)، budget سراسری؛ `/cities` ناشناس با budget `public`. پارامتر غایب/غیرعددی ← ۴۰۰ (binding)، خارج از بازه ← ۴۲۲.
- **Dockerfile:** مرحله‌ی bundle حالا یک تابع `bundle <project> <startup> <context> <output>` دارد؛ هر ماژول تازه یک خط اضافه می‌کند. تست `DockerTests` همین شکل را چک می‌کند (با جهش: حذف `efbundle-geo` از ENTRYPOINT تست را قرمز می‌کند).

### Task B-17 (KAN-33): محتوا، app config و فهرست‌های data-driven

**مسیرها:** `GET /v1/app/config` (ناشناس)، `GET /v1/content/{key}` (`about|terms|privacy`، ناشناس، ۴۰۴ اگر منتشر نشده)، `GET /v1/support/info` (ناشناس)، `GET /v1/r/doc-types` (policy رستوران)، `GET /v1/c/doc-types` (policy پیک)، `GET /v1/r/reject-reasons` (policy رستوران).

**مدل:** `AppConfig` (تک‌ردیف)، `ContentPage` (key، title، body، version، publishedAt)، `SupportContact`، `Faq`، `SocialLink`، `DocType` (Audience ∈ {restaurant, courier}، label، hint، required، accept[]، maxMb، sortOrder، isActive)، `RejectReason` (label، sortOrder، isActive). فهرست‌ها فقط موارد فعال، مرتب با `SortOrder`.

**تست‌های قرمز (نوشته شده، برانچ KAN-33):** `Dokoon.Modules.Content.Tests` (دامنه + handler + validator: کلید نامعتبر ← ۴۲۲، کلید معتبر منتشرنشده ← `NOT_FOUND`)، `Dokoon.Modules.Content.IntegrationTests` (جدول‌ها و فیلتر فعال/ترتیب)، `Dokoon.Api.IntegrationTests/ContentEndpointTests.cs` (ناشناس بودن، ۴۰۳ مخاطب اشتباه، پیش‌فرض app config)، `Dokoon.ContractTests/ContentContractTests.cs` (`AppConfig`، `DocType` رستوران و پیک)، guard-rail مخاطب در `Dokoon.Api.Tests`.

- [ ] قدم‌ها مثل B-16: قرمز ← دامنه ← handlerها ← persistence (`Content_Initial`) ← endpointها ← policyهای مخاطب ← سیم‌کشی (`efbundle-content`، k6 `perf/k6/content/*.js`) ← تأیید. کامیت: `feat(content): add app config, content pages, support info and data-driven lists (KAN-33)`.

**وضعیت: پیاده‌سازی شد (۲۰۲۶-۱۲-۰۲).** تصمیم‌های اجرا (Rulings):
- **policyهای مخاطب** (`customer`، `restaurant`، `courier`، `admin`) همه با یک حلقه در `AuthorizationPolicies` ثبت می‌شوند؛ گروه `/r` و `/c` هر ماژول policy را روی گروه می‌گذارد. guard-rail هر route زیر `/v1/r/` و `/v1/c/` (به‌جز `auth`) را چک می‌کند.
- **شکل‌های جدا برای هر قرارداد:** `DocType` رستوران `{id,label,hint,required,accept,maxMb}`، پیک `{id,label,sub,required}`؛ FAQ با `q`/`a`. `hint`/`sub` خالی حذف می‌شود (نه `null`) چون schema آن را `string` می‌گوید.
- **app config پیش‌فرض** از `Content:AppConfig:*` (پیش‌فرض `1.0.0`، `[neshan, balad]`، `neshan`)؛ اعتبارسنجی در start-up (fail-closed) با همان قواعد `AppConfig.Create`. ردیف ذخیره‌شده‌ی ادمین برنده است (جدیدترین با UUIDv7).
- **ستون‌های JSON:** `maps`، `features` و `accept` به‌صورت `jsonb` با value comparer.
- **کلید صفحه:** دقیقاً `about|terms|privacy` با حروف کوچک؛ غیر از آن ← ۴۲۲، منتشرنشده ← ۴۰۴.
- **Infrastructure محتوا** مثل Identity `FrameworkReference` به ASP.NET Core دارد (برای `Bind`)؛ تست معماری فقط Domain/Application را محدود می‌کند.

### Task B-18 (KAN-34): رسانه

**مسیر:** `POST /v1/uploads` (multipart، فیلد `file`، احراز هویت، budget `upload`، `RequestSizeLimit` حدود ۵MB + سربار) ← ۲۰۱ `{id, url}`.

**جریان handler (`UploadImageCommand(ownerId, Stream, declaredLength)`):** طول > ۵MB ← `UPLOAD_TOO_LARGE` (۴۱۳ با نگاشت endpoint یا ۴۲۲؛ در Rulings ثبت شود) ← sniff magic bytes ← نوع ناشناخته ← `UPLOAD_TYPE_NOT_ALLOWED` (۴۱۵/۴۲۲) ← decode با `IImageProcessor` (سقف پیکسل؛ خراب ← `UPLOAD_INVALID_IMAGE`) ← re-encode بدون metadata ← `IObjectStorage.PutAsync(key, bytes, contentType)` ← `Upload` در DB ← `IObjectStorage.SignedGetUrl(key, 10 دقیقه)`.

**تست‌های قرمز (نوشته شده، برانچ KAN-34):** `Dokoon.Modules.Media.Tests` (sniffer با بایت‌های واقعی، handler با fakeها، `Upload` دامنه، کلید ذخیره‌ی مستقل از نام فایل)، `SkiaImageProcessorTests` (تصویر JPEG با EXIF/GPS ساخته‌شده در تست ← خروجی بدون EXIF؛ بمب پیکسلی رد می‌شود)، `Dokoon.Modules.Media.IntegrationTests` (S3 واقعی با کانتینر SeaweedFS: put و دریافت با URL امضاشده، انقضا)، `Dokoon.Api.IntegrationTests/UploadEndpointTests.cs` (۴۰۱ بدون توکن، ۲۰۱ برای PNG، رد GIF/فایل متنی با پسوند jpg، رد بیش از ۵MB)، `Dokoon.ContractTests` (شکل `{id, url}`).

- [ ] قدم‌ها: قرمز ← بررسی مجوز و افزودن پکیج‌ها ← sniffer و دامنه ← processor ← storage + تنظیمات fail-closed (`Storage:PublicEndpoint`) ← handler ← persistence (`Media_Initial`) ← endpoint ← سیم‌کشی (`efbundle-media`، k6 `perf/k6/media/upload.js`) ← تأیید. کامیت: `feat(media): add image upload with re-encoding and signed urls (KAN-34)`.

**وضعیت: پیاده‌سازی شد (۲۰۲۶-۱۲-۰۲).** تصمیم‌های اجرا (Rulings):
- **پکیج‌ها:** `SkiaSharp` و `SkiaSharp.NativeAssets.Linux.NoDependencies` ۴٫۱۵۸٫۰ (MIT)، `AWSSDK.S3` ۴٫۱٫۳٫۱ (Apache-2.0).
- **خطای حجم و نوع ۴۲۲ است** (`UPLOAD_TOO_LARGE`، `UPLOAD_TYPE_NOT_ALLOWED`، `UPLOAD_INVALID_IMAGE`)؛ بدنه‌ی بزرگ‌تر از ۵MB + ۶۴KB را Kestrel با ۴۱۳ می‌بُرد. خواندن جریان هم سقف دارد، حتی اگر طول اعلام‌شده دروغ باشد.
- **جهت EXIF پیش از حذف اعمال می‌شود** (چرخش ۹۰/۱۸۰/۲۷۰)، وگرنه عکس گوشی کج ذخیره می‌شد. حالت‌های آینه‌ای نادرند و همان‌طور می‌مانند.
- **decode ناقص رد می‌شود** (`SKCodecResult` باید `Success` باشد)؛ فرمت decode‌شده باید با sniff یکی باشد.
- **ترتیب ذخیره:** اول شیء در S3، بعد ردیف در DB؛ شکست commit یک شیء بی‌صاحب می‌گذارد (بدهی: job پاک‌سازی)، هرگز ردیفی که به هیچ اشاره کند.
- **`Storage:PublicEndpoint`** بیرون از Development اجباری و `https` است (fail-closed)؛ `ci-env.sh` و compose آن را پر می‌کنند. URL امضاشده با client جدا روی همین آدرس ساخته می‌شود. نیم ثانیه حاشیه تا `X-Amz-Expires` دقیقاً ۶۰۰ بماند.
- **SeaweedFS** checksumهای جریانی SDK v4 را نمی‌پذیرد: `RequestChecksumCalculation = WHEN_REQUIRED` و `UseChunkEncoding = false`. bucket در اولین put ساخته می‌شود.
- **فقط کلاینت Bearer:** فیلتر CSRF بدنه‌ی غیر JSON را برای نشست کوکی رد می‌کند، پس پیک (کوکی) فعلاً از `/uploads` آپلود نمی‌کند. مدارک پیک در B-29 مسیر خودش را دارد (`/c/documents/{type}`)؛ آنجا باید CSRF را برای multipart با توکن antiforgery اجازه داد.
- **بدهی:** پاک‌سازی شیءهای بی‌صاحب و آپلودهایی که هیچ ماژولی به آن‌ها ارجاع نداده؛ نمایش عمومی عکس غذا (B-26).
- **پس از بازبینی نهایی (۳ مورد مهم، رفع‌شده با تست قرمز ← سبز):**
  1. *هزینه‌ی حافظه:* فایل ۵MB کم‌آنتروپی می‌تواند ۴۰ مگاپیکسل باشد (حدود ۱۶۰MB پیکسل، با دو کپی ۳۲۰MB). حالا decode در اندازه‌ی نزدیک به نهایی (`SkiaImageProcessor.DecodeSize`، JPEG هشتم‌ها، WebP آزاد)، بدون کپی اضافه، و حداکثر `MediaPolicy.MaxConcurrentDecodes = 2` decode هم‌زمان با `ThrottledImageProcessor` (انتظار async، با لغو). `IImageProcessor` حالا `ReencodeAsync` است.
  2. *اتصال DB در طول کار کند:* `INonTransactionalCommand` در BuildingBlocks؛ `TransactionBehavior` برای آن تراکنش باز نمی‌کند و `UploadRepository.AddAsync` همان یک ردیف را آخر کار ذخیره می‌کند. client S3 حالا ۱۵ ثانیه timeout دارد. این نشانگر فقط برای commandهایی است که همه‌ی نوشتنشان یک save اتمیک است.
  3. *(B-17)* تنظیم `Content:AppConfig:Maps` حالا فهرست را جایگزین می‌کند (پیش‌تر binder به پیش‌فرض اضافه می‌کرد و بلد خاموش‌شدنی نبود) و اعتبارسنجی همان قواعد `AppConfig.Create` را اجرا می‌کند.
  - موارد جزئی بازبینی (جهت‌های آینه‌ای EXIF، تست ۴۱۳ با بدنه‌ی بزرگ‌تر، تست قرارداد آپلود، URL امضاشده برای ماژول‌های دیگر در `IUploadQuery`، ساخت bucket هنگام deploy، تست دود Skia داخل ایمیج، guard-rail برای `AllowAnonymous`) در ledger ثبت شده و برای تسک‌های بعدی مانده‌اند.

---

## قواعد سراسری E2
- همه‌ی قواعد `CLAUDE.md` و baseline امنیتی. **هیچ حرف فارسی در کد/تست/migration** (در تست، ارقام فارسی به‌صورت escape `۱`). **ابزار Write ممکن است escapeها را به حرف تبدیل کند**: بعد از نوشتن، `bash scripts/verify-repo.sh` را اجرا کنید.
- هر ماژول تازه: پروژه‌ها در `Dokoon.slnx`، ماژول در `Program.cs`، bundle در Dockerfile و تست `DockerTests`، migration با role مالک (بدون grant دستی؛ `ALTER DEFAULT PRIVILEGES` کافی است).
- قبل از هر PR: `bash scripts/pre-pr.sh --image`؛ PR تا سبز شدن `gh pr checks` تمام نیست.
- بعد از هر تسک: بخش «Rulings» همین سند را مثل E1 پر کنید و Definition of Done را در PR تیک بزنید.
