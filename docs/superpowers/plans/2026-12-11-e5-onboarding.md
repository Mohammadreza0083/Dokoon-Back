# E5 ثبت‌نام همکاران و ناوگان (Onboarding) — Implementation Plan

> **برای اجراکننده:** قبل از هر چیز `CLAUDE.md` ریشه، اسکیل `dotnet-security` و همین سند را کامل بخوان. این سند را یک ارشد برای یک تازه‌کار نوشته است: هر جا «چرا» آمده، دلیلش را بفهم و بعد کد بزن. اگر جایی با کد واقعی نمی‌خواند، **حدس نزن**: در بخش «Rulings» (بخش ۱۴) بنویس و از مالک بپرس.
> **Status** Red-test stack prepared on 2026-12-11. Feature implementation is pending.

**Goal:** Epic E5 (KAN-9: B-28..B-31). رستوران و پیک مستقل بتوانند ثبت‌نام کنند و مدرک بفرستند، ناوگان‌ها (تاکسی/تیم موتوری) راننده‌هایشان را خودشان اضافه کنند، و رستوران و پیک بتوانند درخواست تغییر شبا بدهند. تأیید و رد هنوز کار ادمین (E11) است؛ در این فاز ما فقط «بیننده‌ایم» و داده‌ی تأییدشده و تأییدنشده از seed توسعه می‌آید.

**Architecture:** ماژول تازه‌ی `src/Modules/Onboarding` (schema `onboarding`). ارتباط با Identity، Catalog، Content، Media و Geo فقط از راه `*.Contracts` و رویداد Outbox. CQRS با `Mediator`، endpoint لاغر، `Result`/`Error`، validator برای هر request.

**Spec:** طراحی بخش‌های ۵ (Onboarding)، ۸ و ۱۰ (Fleet) · `docs/TASKS-BACKEND.md` (B-28..B-31) · قرارداد رستوران (`/r/registration*`، `/r/doc-types`، `/r/docs`، `/r/me`، `/r/me/sheba-change`) · قرارداد پیک (`/c/me`، `/c/doc-types`، `/c/registration`، `/c/documents/{type}`، `/c/sheba-change`) · `docs/contract-notes.md` فرانت (یادداشت‌های ۲۱، ۲۶، ۲۸، ۳۱، ۳۵).

---

## ۰. قبل از شروع (برای تازه‌کار)

1. **قرارداد مال فرانت است.** فایل‌های `contracts/*.yaml` در git نیستند؛ در هر worktree تازه `bash scripts/fetch-contracts.sh` بزن. ما به مخزن فرانت دسترسی نوشتن نداریم. هر جا این طرح چیزی بیرون از قرارداد فعلی می‌خواهد (مثلاً وضعیت `new`)، در بخش ۱۳ («یادداشت برای فرانت») ثبت شده و مالک آن را به برنامه‌نویس فرانت می‌دهد. تو در کد بک‌اند همان رفتار این طرح را پیاده کن.
2. **E4 را الگو بگیر.** ماژول `Catalog` تازه‌ترین و تمیزترین نمونه است. قبل از نوشتن هر لایه، فایل هم‌ارزش در Catalog را باز کن:
   - Domain: `Catalog.Domain/Restaurants/Restaurant.cs` (aggregate با `Result`، سازنده‌ی خصوصی، `Create` ایستا).
   - Application: `Catalog.Application/Panel/PanelRequests.cs` (command + validator + handler کنار هم).
   - Endpoints: `Catalog.Endpoints/PanelEndpoints.cs` (endpoint لاغر، policy، rate-limit، `Produces`).
   - Infrastructure: `Catalog.Infrastructure/Persistence/*` (DbContext، Specification، store).
   - رویداد بین ماژولی: `DeleteCatalogSearchHistory` در `CatalogExploreStore.cs` (مصرف‌کننده‌ی `SubjectSuspended`).
3. **ترتیب هر تسک همیشه این است:** تست قرمز ← دیدن قرمز ← Domain ← Application ← Infrastructure + migration ← Endpoint ← Scalar/OpenAPI ← k6 ← `bash scripts/pre-pr.sh` ← PR.
4. **هیچ حرف فارسی در کد نیست.** پیام خطاها انگلیسی‌اند؛ فرانت از روی `code` متن فارسی را نشان می‌دهد. ارقام فارسی در داده‌ی تست با escape (`۱`).

---

## ۱. وضعیت شروع (بررسی ۲۰۲۶-۱۲-۱۱، `main` = `92afe5a`)

- E0 تا E4 مرج شده‌اند (آخرین: PR #19).
- Identity امروز وضعیت رستوران و پیک را از stand-in `PendingPartnerStatusReader` می‌گیرد که برای همه `pending` برمی‌گرداند (`Identity.Infrastructure/Sessions/PendingPartnerStatusReader.cs`). در T2 و T3 جایش را پیاده‌سازی واقعی می‌گیرد.
- Catalog رستوران را با `Status = Pending | Active | Suspended` نگه می‌دارد و `/r/*` برای کاربری که رستوران ندارد ۴۰۳ می‌دهد (`ManagedRestaurants`). `/r/me` هنوز `shebaMasked`، `ownerName` و `pendingShebaChange` واقعی ندارد.
- Content جدول `doc_types` را دارد ولی خالی است (ادمین پر می‌کند) و فیلد `stage` و کلید پایدار ندارد.
- Media فقط عکس می‌پذیرد (`jpeg/png/webp`، حداکثر ۵MB، بازپردازش و حذف EXIF). PDF پشتیبانی نمی‌شود.
- OTP در Identity «هدف» (purpose) ندارد: هر کد فقط برای ورود است.
- `Audience.FleetManager` در Identity تعریف شده ولی هیچ مسیر ورودی ندارد.

---

## ۲. تصمیم‌های مالک (۲۰۲۶-۱۲-۱۱)

1. **ناوگان دو حالت دارد:**
   - **پیک تک‌نفره (مستقل):** خودش ثبت‌نام می‌کند و این مدارک را می‌فرستد: **گواهی عدم سوء پیشینه**، **گواهی‌نامه**، **کارت ماشین یا موتور**، **کارت ملی**.
   - **گروهی (ناوگان، مثلاً تاکسی درون‌شهری یا تیم موتوری):** ما به ناوگان دسترسی می‌دهیم و خودشان راننده‌هایشان را اضافه می‌کنند. **همه‌ی مسئولیت مدارک راننده با مدیر ناوگان است، نه ما.** پس راننده‌ی ناوگان در سیستم ما هیچ مدرکی نمی‌فرستد و ما هیچ مدرکی از او نمی‌خواهیم.
2. **تأیید:** در این فاز هیچ endpoint تأیید/رد ساخته نمی‌شود (کار E11). برای توسعه، seed چند رستوران، پیک و ناوگان تأییدشده و چند تأییدنشده می‌سازد. ما فعلاً فقط بیننده‌ایم.
3. **انقضای مدرک پیک:** **فقط هشدار.** مدرک منقضی جلوی آنلاین شدن یا کار پیک را نمی‌گیرد.
4. **قرارداد `/f` (پنل ناوگان):** قرارداد کامل نمی‌نویسیم و PR فرانت نمی‌دهیم. یک پیش‌نویس حداقلی در همین مخزن (`docs/contracts/dokoon-fleet-openapi.draft.yaml`) و endpointهای حداقلی می‌سازیم؛ بعداً مالک آن را نهایی می‌کند.
5. **T9 از E4** (PR قرارداد فرانت) کار برنامه‌نویس فرانت است و یادداشتش به او داده شده. سهم ما فقط به‌روزرسانی `contracts/contracts.lock` پس از مرج آن‌هاست (خارج از این طرح).

---

## ۳. تصویر کلی (اول این را بفهم)

```
                      ┌──────────────── Onboarding (schema onboarding) ─────────────────┐
 /r/registration ───▶ │ RestaurantApplication ──(outbox)── RestaurantApplicationSubmitted ──▶ Catalog: Restaurant(Pending)
 /r/docs        ───▶ │ PartnerDocument (owner = user, docType from Content, upload from Media)
 /c/registration ───▶ │ Courier (independent: FleetId = null)                               │
 /c/documents/{t}───▶ │ PartnerDocument + Media ingest                                       │
 /f/drivers     ───▶ │ Fleet ─< Courier (fleet driver: FleetId != null, no documents)       │
 */sheba-change ───▶ │ ShebaChangeRequest (+ step-up OTP from Identity)                     │
                      └──────────────────────────────────────────────────────────────────────┘
        ▲ Onboarding.Contracts: IPartnerStatusQuery, IRestaurantPayoutInfo, ICourierDirectory, IFleetManagerQuery
        │
 Identity (status in sign-in, /f sign-in), Catalog (/r/me), Dispatch later (E7)
```

- **چرا ماژول جدا؟** ثبت‌نام، مدرک و شبا داده‌ی حساس و چرخه‌ی عمر جدا دارند (در انتظار، رد، تأیید). Catalog فقط «رستوران قابل‌نمایش» را می‌شناسد. اگر این‌ها را در Catalog بگذاریم، Catalog هم داده‌ی بانکی نگه می‌دارد و هم منو، و مرزش خراب می‌شود.
- **چه کسی مالک چیست:**
  - Onboarding: درخواست ثبت‌نام رستوران، پروفایل پیک، ناوگان، مدارک، شبا و درخواست تغییر شبا.
  - Catalog: خود رستوران (نام، آدرس، منو، ساعت). وقتی درخواست ثبت می‌شود، Catalog یک رستوران `Pending` می‌سازد تا مدیر بتواند همان موقع منو و ساعت را آماده کند.
  - Identity: کاربر، OTP، نشست. فقط می‌پرسد «وضعیت این کاربر چیست؟».
- **وضعیت‌ها:**

| سطح | مقادیر روی سیم | معنی |
|---|---|---|
| رستوران (`RestaurantAuth.status`، `RegistrationStatus.status`) | `new`، `pending`، `needs_docs`، `rejected`، `active` | `new` = این شماره هنوز درخواستی نداده (یادداشت ۲۶ فرانت). `needs_docs` ذخیره نمی‌شود: یعنی `pending` و دست‌کم یک مدرک اجباری مرحله‌ی `registration` نیامده یا رد شده. |
| پیک (`Me.status`) | `new`، `pending`، `approved`، `rejected`، `suspended` | `new` و `rejected` پیشنهاد یادداشت ۳۱ فرانت‌اند. راننده‌ی ناوگانِ فعال در ناوگانِ فعال = `approved`؛ راننده‌ی غیرفعال یا ناوگانِ تعلیق‌شده = `suspended`. |
| ناوگان | `active`، `suspended` | فقط ادمین (E11) عوضش می‌کند؛ فعلاً seed. |

---

## ۴. پشته‌ی برانچ‌ها

| # | تسک | Jira | برانچ (هر کدام روی قبلی) |
|---|---|---|---|
| T1 | آماده‌سازی E5: ماژول Onboarding، value objectها، doc type با stage و key، ingest در Media، OTP با purpose | KAN-9 | `feature/KAN-9-e5-groundwork` |
| T2 | B-28 ثبت‌نام رستوران | KAN-44 | `feature/KAN-44-restaurant-registration` |
| T3 | B-29 ثبت‌نام پیک مستقل | KAN-45 | `feature/KAN-45-courier-registration` |
| T4 | B-30 ناوگان و سطح `/f` | KAN-46 | `feature/KAN-46-fleets` |
| T5 | B-31 تغییر شبا | KAN-47 | `feature/KAN-47-sheba-change` |
| T6 | seed توسعه‌ی E5 + k6 + مستند | KAN-9 | `feature/KAN-9-e5-seed` |

- برای هر برانچ worktree جدا زیر `.worktrees/` بساز. بعد از سبز شدن هر برانچ، برای برانچ‌های بالاتر `git rebase --update-refs`. base هر PR برانچ پایینی است؛ مرج فقط با مالک.
- هر تسک seed مربوط به خودش را هم به `deploy/db/seed/onboarding-dev.json` اضافه می‌کند (بخش ۱۰)؛ T6 فقط جمع‌بندی، تست seed و k6 است. اگر ترجیح می‌دهی seed را یک‌جا در T6 بنویسی، اشکالی ندارد، ولی تست‌های یکپارچه‌ی هر تسک باید fixture خودشان را بسازند و به seed وابسته نباشند.

---

## ۵. T1 — آماده‌سازی E5 (KAN-9)

### ۵.۱ ماژول Onboarding
1. `dotnet new dokoon-module -n Onboarding` (قالب در `templates/`). خروجی پنج پروژه است: Domain، Application، Infrastructure، Endpoints، Contracts.
2. مثل T2 در E4 (`docs/superpowers/plans/2026-12-07-e4-catalog.md` بخش ۵) این‌ها را سیم‌کشی کن. **هیچ‌کدام را جا نینداز؛ CI دقیقاً همین‌ها را چک می‌کند:**
   - پروژه‌ها در `Dokoon.slnx`.
   - ثبت ماژول در `src/Bootstrapper/Dokoon.Api/Program.cs`.
   - `efbundle-onboarding` در `Dockerfile` و تست `DockerTests`.
   - migration در `ApiStackFixture.MigrateAsync` (تست‌های یکپارچه).
   - پروژه‌های تست در `scripts/test-projects.sh`.
   - اسکن ماژول در `Dokoon.ArchitectureTests` (مثل کاری که T8 برای Catalog کرد).
3. `OnboardingDbContext` با `HasDefaultSchema("onboarding")`، `AddOutboxDispatcher<OnboardingDbContext>()` و جدول outbox/inbox مثل Customers.
4. **migration اول** فقط جدول‌های پایه‌ی T1 را ندارد؛ هر تسک migration خودش را اضافه می‌کند. T1 فقط migration خالی `Onboarding_Initial` با outbox/inbox می‌سازد.

### ۵.۲ value objectها در `Dokoon.SharedKernel`
طراحی بخش ۶ این دو را خواسته است. هر دو `Result<T> Create(string raw)` دارند و **قبل از اعتبارسنجی** ورودی را نرمال می‌کنند.

- **`Sheba`:**
  - نرمال‌سازی: ارقام فارسی/عربی ← ASCII، حذف فاصله و `-`، حروف بزرگ، اگر با `IR` شروع نشده و ۲۴ رقم است `IR` اضافه شود (یادداشت KAN-60 فرانت: «نبودِ IR پذیرفته می‌شود»).
  - قاعده: `^IR\d{24}$` و چک‌سام **ISO 7064 mod-97**: چهار نویسه‌ی اول را به آخر ببر، `I`=18 و `R`=27، عدد حاصل mod 97 باید ۱ باشد. با `BigInteger` یا محاسبه‌ی تکه‌تکه (هر بار ۹ رقم) حساب کن.
  - خطا: `SHEBA_INVALID` (۴۲۲).
  - `Masked`: `IR62 **** **** **** **** 4567` (همان مثال قرارداد): دو رقم اول بعد از IR و چهار رقم آخر پیدا، بقیه ستاره، گروه‌های چهارتایی.
  - `ToString()` را override کن که **نسخه‌ی ماسک‌شده** را بدهد تا اگر کسی اشتباهی لاگش کرد، شبای کامل لو نرود. مقدار کامل فقط از `Value` خوانده می‌شود.
- **`NationalId` (کد ملی):**
  - نرمال‌سازی ارقام، ۱۰ رقم.
  - چک‌سام: `s = Σ d[i] * (10 - i)` برای i=0..8، `r = s % 11`، رقم کنترل (`d[9]`) اگر `r < 2` برابر `r` و در غیر این صورت `11 - r`. ده رقم یکسان (`0000000000`، `1111111111`، ...) نامعتبرند.
  - خطا: `NATIONAL_ID_INVALID` (۴۲۲).
  - `Masked`: `******1234`.
- **تست‌ها (قبل از کد):** `SharedKernel.Tests/ShebaTests.cs` و `NationalIdTests.cs`:
  - شبای معتبر واقعی‌نما (با چک‌سام درست؛ خودت یکی بساز و در تست توضیح بده چطور ساختی)، بدون IR، با فاصله، با ارقام فارسی (escape)، چک‌سام غلط، طول غلط، حروف اضافه.
  - کد ملی معتبر، چک‌سام غلط، ده رقم یکسان، ۹ رقم.
  - `ToString()` هرگز مقدار کامل را برنمی‌گرداند.

### ۵.۳ Content: doc type با `stage` و `key`
**چرا:** قرارداد رستوران `DocType.stage` (`registration`/`later`) دارد و ویزارد فرانت فقط `registration` را نشان می‌دهد. پیک هم `/c/documents/{type}` و `Me.docs[].type` دارد و باید یک شناسه‌ی پایدار باشد.

1. در `Content.Domain/Lists.cs` به `DocType`:
   - `Key` (رشته‌ی ASCII، `^[a-z0-9-]{2,40}$`، یکتا در هر audience)، مثل `national-id-card`.
   - `Stage` (enum `Registration`، `Later`؛ پیش‌فرض `Registration`).
2. migration در Content. ردیف‌های موجود (اگر هست) `key` = `id` به‌صورت رشته و `stage` = `registration`.
3. `DocTypeView` و پاسخ‌ها: `RestaurantDocTypeResponse` فیلد `stage` و (در T2) `uploaded` را می‌گیرد. `CourierDocTypeResponse` همان `id` را می‌دهد. **شناسه‌ی روی سیم همان `id` (Guid) است**؛ `key` فقط برای seed، لاگ و تست است.
4. **Content.Contracts** (امروز خالی است) این را می‌گیرد:
   ```csharp
   public sealed record PartnerDocType(Guid Id, string Key, bool Required, string Stage, IReadOnlyList<string> Accept, int MaxMb);
   public interface IPartnerDocTypes
   {
       Task<IReadOnlyList<PartnerDocType>> ActiveAsync(PartnerKind kind, CancellationToken ct); // kind: Restaurant | Courier
   }
   ```
   Onboarding با این می‌فهمد کدام مدارک اجباری‌اند.
5. **محدودیت فعلی:** چون Media فقط عکس می‌گیرد، validator دامنه‌ی `DocType` در این فاز `accept` را فقط از `image/jpeg`، `image/png`، `image/webp` می‌پذیرد و `maxMb ≤ 5`. PDF در بخش ۱۵ (تصمیم‌های باز) آمده است.

### ۵.۴ Media: ingest برای ماژول‌های دیگر
**چرا:** قرارداد پیک `POST /c/documents/{type}` را `multipart/form-data` با خود فایل تعریف کرده، نه با `uploadId`. پس Onboarding باید فایل را به Media بدهد، ولی Onboarding حق ندارد مستقیم به storage دست بزند.

1. در `Media.Contracts`:
   ```csharp
   public interface IPrivateImageIngest
   {
       /// Same pipeline as POST /uploads: size limit, magic-byte sniffing, re-encode, EXIF strip, private key.
       Task<Result<Guid>> IngestAsync(Stream content, long? declaredLength, Guid ownerId, CancellationToken ct);
   }
   ```
2. پیاده‌سازی در Media.Infrastructure از **همان** کدی استفاده می‌کند که `UploadImageCommandHandler` استفاده می‌کند. منطق را کپی نکن؛ آن را به یک سرویس مشترک داخل Media.Application ببر و هر دو (handler و ingest) صدایش بزنند.
3. تست: `Media.IntegrationTests/PrivateImageIngestTests.cs` — عکس معتبر ← `uploadId` که `IUploadQuery.GetOwnedAsync(id, owner)` پیدایش می‌کند؛ فایل غیرعکس ← خطای همان کد `POST /uploads`؛ بیش از ۵MB ← همان خطا؛ مالک دیگر ← null.

### ۵.۵ Identity: OTP با هدف (step-up)
**چرا:** تغییر شبا (T5) «کد تازه» می‌خواهد. اگر همان کد ورود را قبول کنیم، کسی که فقط چند لحظه پیش وارد شده با همان کد شبا را عوض می‌کند و کد ورود دیگر هم مصرف می‌شود. یادداشت ۲۸ و ۳۵ فرانت هم می‌گوید کد باید به **شماره‌ی خود حساب** برود و کدی که به شماره‌ی دیگری رفته رد شود.

1. `OtpChallenge` فیلد `Purpose` می‌گیرد: `SignIn` (پیش‌فرض، همه‌ی ردیف‌های قبلی) و `ShebaChange`. migration در Identity با مقدار پیش‌فرض `sign-in`.
2. مسیر ورود فعلی فقط challengeهای `SignIn` را می‌بیند و مصرف می‌کند. **این را با تست ثابت کن**: کدی که برای `ShebaChange` صادر شده در `/auth/otp/verify` قبول نمی‌شود و برعکس.
3. در `Identity.Contracts`:
   ```csharp
   public sealed record StepUpChallenge(int ResendAfterSec, int CodeLength);
   public interface IStepUpOtp
   {
       /// Sends a fresh code to the user's own phone. Same throttling as sign-in (phone/IP/device).
       Task<Result<StepUpChallenge>> RequestAsync(Guid userId, OtpPurpose purpose, string? clientIp, string? deviceId, CancellationToken ct);
       /// Constant-time check, max 5 attempts, 2 minutes, single use.
       Task<Result> ConfirmAsync(Guid userId, OtpPurpose purpose, string code, CancellationToken ct);
   }
   ```
   `OtpPurpose` هم در Contracts است. شماره را از `userId` خود Identity پیدا کن؛ **هیچ‌وقت شماره از کلاینت نگیر.**
4. کد ۱۲۳۴ در dev/staging همان قاعده‌ی فعلی را دارد.
5. تست‌ها: `Identity.Tests` برای purpose و `Identity.IntegrationTests/StepUpOtpTests.cs` (کد درست، کد غلط ۵ بار ← قفل، کد منقضی، مصرف دوباره، purpose دیگر).

The 60-second resend cooldown is scoped to phone and purpose. The hourly phone, IP and device budgets count sign-in and Sheba-change challenges together.

### ۵.۶ Identity: وضعیت همکار از Onboarding
1. در `Onboarding.Contracts`:
   ```csharp
   public interface IPartnerStatusQuery
   {
       Task<string> RestaurantStatusAsync(Guid userId, CancellationToken ct); // new | pending | needs_docs | rejected | active
       Task<string> CourierStatusAsync(Guid userId, CancellationToken ct);    // new | pending | approved | rejected | suspended
   }
   ```
2. در Identity، `PendingPartnerStatusReader` حذف و یک adapter (`OnboardingPartnerStatusReader`) جایش ثبت می‌شود که `IPartnerStatusQuery` را صدا می‌زند. Identity.Infrastructure به `Onboarding.Contracts` ارجاع می‌دهد (مجاز است؛ فقط Contracts).
3. `PartnerStatuses` در Identity ثابت‌های تازه را می‌گیرد.
4. پیاده‌سازی واقعی `IPartnerStatusQuery` در T2 (رستوران) و T3 (پیک) کامل می‌شود؛ در T1 هر دو `new` برمی‌گردانند.

### ۵.۷ تست‌های T1
- `ArchitectureTests`: ماژول Onboarding اسکن شود؛ guard-rail validator و «endpoint فقط با Application حرف می‌زند» برایش اجرا شود.
- `RepoTests`: اگر تستی برای فهرست efbundleها یا پروژه‌ها هست، Onboarding را بشناسد.
- همه‌ی تست‌های بالا (۵.۲ تا ۵.۵).

---

## ۶. T2 — B-28 ثبت‌نام رستوران (KAN-44)

### ۶.۱ دامنه
- **`RestaurantApplication`** (aggregate، جدول `restaurant_applications`):
  - `Id`، `ManagerUserId` (یکتا)، `Name`، `AddressText`، `Lat`، `Lng`، `CityId`، `Sheba` (رشته‌ی کامل، ستون `sheba`)، `AllowCash`، `Status` (`Pending`، `Rejected`، `Active`)، `RejectReason?`، `SubmittedAt`، `DecidedAt?`، `xmin` برای هم‌زمانی.
  - `Submit(...)`: کاربر تازه ← `Pending`. اگر قبلاً `Rejected` بوده، همان ردیف با داده‌ی تازه به `Pending` برمی‌گردد (ثبت دوباره پس از رد). اگر `Pending` یا `Active` است ← خطای `ALREADY_REGISTERED` (۴۰۹).
  - قواعد نام و آدرس همان قواعد `Restaurant` در Catalog است (نام ۲..۸۰، آدرس ۸..۳۰۰). عددها را از ثابت‌های خود Onboarding بخوان، نه از Catalog.Domain (ارجاع مجاز نیست).
  - رویداد دامنه: `RestaurantApplicationSubmitted(UserId, Name, AddressText, Lat, Lng, CityId, AllowCash)`.
  - `Approve(now)` و `Reject(reason, now)` را هم بساز (برای E11 و تست‌ها)، ولی **هیچ endpointی صدایشان نمی‌زند**. رویدادهای `RestaurantApplicationApproved(UserId)` و `RestaurantApplicationRejected(UserId)`.
- **`PartnerDocument`** (جدول `partner_documents`، مشترک برای رستوران و پیک):
  - `Id`، `OwnerUserId`، `Kind` (`Restaurant`/`Courier`)، `DocTypeId`، `UploadId`، `Status` (`Waiting`، `Approved`، `Rejected`)، `RejectReason?`، `ExpiresAt?` (فقط پیک، `date`)، `SubmittedAt`.
  - برای هر `(OwnerUserId, Kind, DocTypeId)` فقط **یک** ردیف زنده: ارسال دوباره همان ردیف را با upload تازه به `Waiting` برمی‌گرداند و `ExpiresAt` را پاک می‌کند (تمدید مدرک).

### ۶.۲ endpointها (همه با `Policies.Restaurant`، یعنی نشست رستوران)

> **مهم:** قرارداد فعلی روی `/r/registration` نوشته `security: []`. ما **نشست می‌خواهیم** (deny-by-default و یادداشت ۲۶ فرانت: «ثبت‌نام با توکن شماره‌ی تأییدشده»). کاربر اول `/r/auth/otp/verify` می‌زند، وضعیت `new` می‌گیرد و با همان نشست ثبت‌نام می‌کند. قبل از شروع، در `SignInWithOtpCommandHandler` مطمئن شو ورود رستوران برای شماره‌ی تازه کاربر می‌سازد؛ اگر نمی‌سازد، اولین قدم این تسک همین است.

| مسیر | پیام | رفتار |
|---|---|---|
| `POST /v1/r/registration` | `SubmitRestaurantRegistrationCommand` | بدنه‌ی `RegistrationRequest`. اعتبارسنجی: نام، آدرس، `lat`/`lng` در بازه، `Sheba.Create`، `docs` حداکثر ۱۰ مورد. نقطه باید در محدوده‌ی سرویس باشد (`IServiceAreaQuery.CityAtAsync`) وگرنه `OUT_OF_ZONE` (۴۲۲). هر `docs[i]`: `docTypeId` باید doc type فعال رستوران باشد (`DOC_TYPE_UNKNOWN` ۴۲۲) و `uploadId` باید upload خود کاربر باشد (`IUploadQuery.GetOwnedAsync`؛ وگرنه `UPLOAD_NOT_FOUND` ۴۲۲). پاسخ **۲۰۱** `{status: "pending"}`. اگر رستوران `Active` در Catalog برای این مدیر هست (رستوران‌های قدیمی seed) ← ۴۰۹ `ALREADY_REGISTERED`. rate-limit: سیاست تازه‌ی `registration` (۵ در ساعت برای هر کاربر). |
| `GET /v1/r/registration/status` | `GetRestaurantRegistrationStatusQuery` | `{status, reason?, missingDocTypeIds}`. بدون درخواست ← `{status: "new", missingDocTypeIds: []}` (**نه ۴۰۴**؛ پنل با `new` به ویزارد می‌رود). `missingDocTypeIds` = doc typeهای اجباری با `stage=registration` که ردیف زنده‌ی `Waiting`/`Approved` ندارند (رد‌شده‌ها هم «ناقص»اند). `reason` فقط برای `rejected`. |
| `GET /v1/r/doc-types` | (موجود در Content) | حالا `stage` و `uploaded` هم دارد. `uploaded` نیاز به دانستن کاربر دارد: endpoint Content باید `userId` را به query بدهد و handler Content از `Onboarding.Contracts.IPartnerDocumentsQuery.UploadedDocTypeIdsAsync(userId, kind)` بپرسد. **دقت کن:** Content به Onboarding.Contracts وابسته می‌شود و Onboarding به Content.Contracts؛ این دور در Contracts مجاز است ولی اگر تست معماری اعتراض کرد، `uploaded` را در Onboarding بساز: endpoint `/r/doc-types` را به Onboarding منتقل کن که از `IPartnerDocTypes` بخواند و `uploaded` را خودش اضافه کند (ترجیح من همین دومی است؛ ساده‌تر است و دور ندارد). |
| `POST /v1/r/docs` | `AttachRestaurantDocumentCommand` | `{docTypeId, uploadId}` با همان قواعد بالا. فقط وقتی درخواست وجود دارد (وگرنه `NOT_REGISTERED` ۴۰۹). وضعیت `Active` هم مجاز است (مدارک `later`). پاسخ ۲۰۱. |

### ۶.۳ Catalog
1. **مصرف‌کننده‌ی `RestaurantApplicationSubmitted`** در Catalog (`CreatePendingRestaurant`): اگر مدیر رستوران ندارد، `Restaurant.Create(managerUserId, details, cityId, defaultFee, now)` با `Pending` و `AllowCash` از درخواست. اگر دارد (ثبت دوباره پس از رد)، نام/آدرس/مختصات را با `UpdateProfile` به‌روز کن و وضعیت را دست نزن. **idempotent** باشد (inbox همین را تضمین می‌کند، ولی منطق هم باید تکرار را تحمل کند).
2. **مصرف‌کننده‌ی `RestaurantApplicationApproved`**: `Activate()`. (`Rejected` در Catalog اثری ندارد؛ رستوران `Pending` می‌ماند.)
3. **`/r/me`:** `shebaMasked` و `pendingShebaChange` را از `Onboarding.Contracts.IRestaurantPayoutInfo` بگیر:
   ```csharp
   public sealed record PayoutInfo(string ShebaMasked, bool PendingShebaChange);
   public interface IRestaurantPayoutInfo { Task<PayoutInfo?> ForManagerAsync(Guid userId, CancellationToken ct); }
   ```
   `ownerName` در درخواست ثبت‌نام نیست و هنوز فرستاده نمی‌شود (بخش ۱۳).
4. `/r/*` برای رستوران `Pending` کار می‌کند (مدیر منو را آماده می‌کند). مشتری رستوران `Pending` را نمی‌بیند (همین امروز درست است؛ تستش را نگه دار).

### ۶.۴ Identity
`IPartnerStatusQuery.RestaurantStatusAsync` واقعی: `new` / `pending` / `needs_docs` / `rejected` / `active`. رستوران‌های قدیمی seed که درخواست ندارند ولی در Catalog `Active`اند: seed (بخش ۱۰) برایشان درخواست `Active` می‌سازد؛ کد نباید به Catalog نگاه کند.

### ۶.۵ تست‌ها (قبل از کد)
- `Onboarding.Tests/Domain/RestaurantApplicationTests.cs`: ثبت اول، ثبت دوباره پس از رد، ثبت دوباره در `Pending`/`Active` ← ۴۰۹، نام/آدرس مرزی، رویداد منتشرشده.
- `Onboarding.Tests/Domain/PartnerDocumentTests.cs`: ارسال دوباره ← `Waiting` و پاک شدن `ExpiresAt`.
- `Api.IntegrationTests/Onboarding/RestaurantRegistrationTests.cs`:
  - بدون نشست ← ۴۰۱؛ با نشست مشتری ← ۴۰۳.
  - ورود شماره‌ی تازه ← `status: "new"`؛ ثبت‌نام ← ۲۰۱؛ ورود دوباره ← `pending`؛ `/r/registration/status` ← `needs_docs` تا وقتی مدرک اجباری نیامده و بعد `pending`.
  - نقطه‌ی بیرون محدوده ← `OUT_OF_ZONE`؛ شبای غلط ← `SHEBA_INVALID` با `details.fields.sheba`.
  - `uploadId` کاربر دیگر ← `UPLOAD_NOT_FOUND` (تست IDOR).
  - بعد از ثبت‌نام، `GET /r/me` رستوران `Pending` را با `shebaMasked` ماسک‌شده نشان می‌دهد و `GET /restaurants/{id}` برای مشتری ۴۰۴ است.
  - شبای کامل **هیچ‌جا** در پاسخ‌ها نیست (روی متن خام پاسخ‌ها `ShouldNotContain`).
- `ContractTests`: پاسخ‌های `/r/registration`، `/r/registration/status`، `/r/doc-types` با قرارداد (با استثنای مقدار `new` که در Rulings ثبت می‌شود).

---

## ۷. T3 — B-29 ثبت‌نام پیک مستقل (KAN-45)

### ۷.۱ دامنه
- **`Courier`** (aggregate، جدول `couriers`):
  - `Id`، `UserId` (یکتا)، `FleetId?` (null = مستقل)، `Name`، `NationalId?`، `Plate?`، `VehicleType` (`Motorcycle`، `Car`)، `Sheba?`، `Status` (`Pending`، `Approved`، `Rejected`، `Suspended`)، `RejectReason?`، `IsActiveInFleet` (فقط راننده‌ی ناوگان)، `CreatedAt`، `xmin`.
  - مستقل: `RegisterIndependent(userId, name, nationalId, plate, vehicleType, sheba, now)` ← `Pending`. `NationalId` و `Sheba` با value objectهای T1. پلاک: متن آزاد ۴..۲۰ نویسه پس از trim و نرمال‌سازی ارقام (قالب پلاک ایرانی را این‌جا سخت نگیر؛ در بخش ۱۵).
  - ثبت دوباره پس از `Rejected` مجاز است (مثل رستوران). در غیر این صورت `ALREADY_REGISTERED`.
  - راننده‌ی ناوگان در T4 ساخته می‌شود.
- مدارک پیک همان `PartnerDocument` با `Kind = Courier`.

### ۷.۲ endpointها (همه با `Policies.Courier`)

| مسیر | پیام | رفتار |
|---|---|---|
| `POST /v1/c/registration` | `RegisterCourierCommand` | بدنه‌ی قرارداد `{name, nationalId, plate, sheba}` + فیلد اختیاری تازه‌ی `vehicleType` (`motorcycle` پیش‌فرض، یا `car`؛ بخش ۱۳). نام ۲..۶۰. ۲۰۱. اگر کاربر راننده‌ی ناوگان است ← ۴۰۹ `ALREADY_REGISTERED`. rate-limit `registration`. |
| `GET /v1/c/doc-types` | (موجود در Content) | چهار مدرک: کارت ملی، گواهی‌نامه، کارت ماشین یا موتور، گواهی عدم سوء پیشینه. برای راننده‌ی ناوگان **فهرست خالی** برمی‌گردد (تصمیم ۱ مالک). اگر مثل T2 endpoint را به Onboarding منتقل کردی، این‌جا هم همان کار را بکن. |
| `POST /v1/c/documents/{type}` | `UploadCourierDocumentCommand` | `multipart/form-data` با یک فیلد `file`. `{type}` = `id` همان doc type. endpoint فقط stream و طول اعلام‌شده را به command می‌دهد؛ handler با `IPrivateImageIngest` عکس را می‌گیرد و `PartnerDocument` را `Waiting` می‌کند. پاسخ **۲۰۲**. فقط برای پیک مستقلی که ثبت‌نام کرده (`NOT_REGISTERED` ۴۰۹)؛ راننده‌ی ناوگان ← ۴۰۳ `FLEET_DRIVER_NO_DOCUMENTS`. سقف بدنه مثل `MediaEndpoints` (`MaxBytes + 64KB`) و rate-limit `upload`. |
| `GET /v1/c/me` | `GetCourierMeQuery` | `Me`: `name`، `phone` (همان کامل؛ قرارداد پیک `phone` دارد و این شماره‌ی خود کاربر است)، `status`، `docs`. برای `new`: `{status: "new", phone, docs: []}`. |

**`Me.docs` دقیقاً این‌طور ساخته می‌شود** (برای پیک مستقل؛ راننده‌ی ناوگان همیشه `[]`):
- برای **هر** doc type فعال پیک یک ردیف: `{type: <id>, status, expiresAt?}`.
- `status`: `ok` = تأییدشده، `wait` = فرستاده‌شده و در انتظار، `bad` = ردشده **یا هنوز فرستاده‌نشده** (یعنی «اقدام لازم است»).
- `expiresAt` فقط برای مدرک تأییدشده‌ای که تاریخ انقضا دارد. **مدرک منقضی همچنان `ok` است** (تصمیم ۳: فقط هشدار). اپ از روی `expiresAt` هشدار را نشان می‌دهد.

### ۷.۳ هشدار انقضا
- `CourierDocumentExpiryScanner` (`BackgroundService` با `PeriodicTimer` و `TimeProvider`، مثل `AccountAnonymizer` در Customers) روزی یک بار مدارک تأییدشده را می‌گردد و برای هر مدرکی که به آستانه‌ی **۳۰ روز مانده**، **۷ روز مانده** یا **منقضی‌شده** رسیده، یک رویداد outbox `CourierDocumentExpiring(UserId, DocTypeId, ExpiresAt, Stage: "30d" | "7d" | "expired")` منتشر می‌کند.
- برای هر مرحله فقط یک بار: ستون `last_expiry_notice` روی `partner_documents`.
- امروز هیچ مصرف‌کننده‌ای ندارد؛ E9 (اعلان‌ها) پوش و پیامکش را می‌فرستد. **مهم:** هیچ جای کد نباید به‌خاطر انقضا وضعیت پیک یا مدرک را عوض کند.
- در `Onboarding.Contracts`:
  ```csharp
  public interface ICourierDirectory
  {
      /// Approved independent courier, or active driver of an active fleet. Expired documents do NOT block (owner decision).
      Task<bool> CanWorkAsync(Guid userId, CancellationToken ct);
      Task<CourierCard?> CardAsync(Guid userId, CancellationToken ct); // name, vehicleType, fleetId
  }
  ```
  E7 (`PUT /c/status`) از همین استفاده می‌کند.

A document remains valid through ExpiresAt. Emit the expired notice on the first following day. When a scan jumps across thresholds, emit only the current notice. The scanner leaves courier and document statuses unchanged.

### ۷.۴ تست‌ها
- `Onboarding.Tests/Domain/CourierTests.cs`: ثبت مستقل، ثبت دوباره، مقادیر نامعتبر.
- `Onboarding.Tests/Application/CourierExpiryScannerTests.cs` با `FakeTimeProvider`: هر آستانه یک رویداد، تکرار نشدن، و ثابت ماندن `status` پس از انقضا.
- `Api.IntegrationTests/Onboarding/CourierRegistrationTests.cs`: ورود شماره‌ی تازه ← `new`؛ ثبت ← ۲۰۱ و `pending`؛ آپلود مدرک multipart ← ۲۰۲ و `wait`؛ فایل غیرعکس ← ۴۲۲؛ `Me.docs` چهار ردیف با `bad` برای نفرستاده‌ها؛ مدرک تأییدشده‌ی منقضی (fixture) ← `ok` با `expiresAt`؛ نشست رستوران ← ۴۰۳؛ کد ملی و شبای غلط ← ۴۲۲.
- `ContractTests`: `/c/me` و `/c/doc-types` (با استثنای `new`/`rejected`).

---

## ۸. T4 — B-30 ناوگان و سطح `/f` (KAN-46)

### ۸.۱ دامنه
- **`Fleet`** (aggregate، جدول `fleets`): `Id`، `Name`، `Type` (`Taxi`، `MotorTeam`)، `ManagerUserId` (یکتا)، `Status` (`Active`، `Suspended`)، `Sheba?`، `CreatedAt`.
  - در این فاز فقط seed آن را می‌سازد. `Create(...)` و `Suspend()` را برای E11 و تست بساز، بی endpoint.
- **راننده‌ی ناوگان** = همان `Courier` با `FleetId`، `Status = Approved` و `IsActiveInFleet`. `NationalId`، `Plate`، `Sheba` و مدارک برایش **null/خالی** است (تصمیم ۱).
  - `Courier.AddToFleet(userId, fleetId, name, vehicleType, now)`.
  - `Fleet.AddDriver` منطق را چک می‌کند: سقف راننده‌ی هر ناوگان (ثابت ۵۰۰؛ بخش ۱۵)، ناوگان باید `Active` باشد (`FLEET_SUSPENDED` ۴۰۹).
- **قاعده‌های شماره:**
  - شماره‌ای که پیک مستقل (هر وضعیتی جز `Rejected`) است ← ۴۰۹ `PHONE_IS_INDEPENDENT_COURIER`.
  - راننده‌ی همین ناوگان ← ۴۰۹ `DRIVER_EXISTS`.
  - راننده‌ی ناوگان دیگر ← ۴۰۹ `DRIVER_IN_OTHER_FLEET`. **پیام خطا نام آن ناوگان را لو نمی‌دهد.**
- **غیرفعال کردن راننده** ← رویداد `CourierAccessRevoked(UserId)`. Identity آن را مصرف می‌کند و **فقط نشست‌های audience پیک** آن کاربر را باطل می‌کند (نشست مشتری همان آدم دست نمی‌خورد). از `SubjectSuspended` استفاده نکن؛ آن کل کاربر را معلق می‌کند.
- **فعال کردن دوباره** فقط `IsActiveInFleet = true`؛ راننده باید دوباره وارد شود.

### ۸.۲ Identity: ورود مدیر ناوگان
1. `ClientApp.FleetManager` اضافه شود (`ToAudience` ← `Audience.FleetManager`).
2. مسیرها زیر `/v1/f/auth`: `POST /otp/request`، `POST /otp/verify`، `POST /refresh`، `POST /logout`، `GET /csrf`. دقیقاً مثل `/r/auth` با همان سازوکار B-59 (Bearer یا کوکی وب با `X-Dokoon-Client: fleet-web`، کوکی‌های `__Host-dokoon_fleet_session` و `__Host-dokoon_fleet_refresh`، CSRF با `dk_csrf`/`X-CSRF-Token`). handler احراز هویت کوکی مسیر `/v1/f/*` را به کوکی ناوگان نگاشت کند.
3. **فقط مدیر ناوگان وارد می‌شود:** در `verify`، **بعد از** درست بودن کد و **قبل از** صدور نشست، با `Onboarding.Contracts.IFleetManagerQuery.IsManagerAsync(userId)` بپرس. اگر مدیر نیست ← ۴۰۳ `NOT_FLEET_MANAGER` و هیچ نشستی صادر نمی‌شود. **ترتیب مهم است:** اگر قبل از چک کد جواب بدهی، هر کسی می‌تواند بفهمد کدام شماره مدیر ناوگان است (شمارش کاربر). در `otp/request` همیشه ۲۰۴ بده، چه مدیر باشد چه نه.
4. پاسخ `verify` (Bearer): `{accessToken, refreshToken, fleet: {id, name, type, status}}`.
5. policy تازه‌ی `AuthorizationPolicies.FleetManager = "fleet-manager"` در `Configure`.
6. ناوگانِ `Suspended`: ورود مجاز است (مدیر باید وضعیت را ببیند) ولی همه‌ی نوشتن‌های `/f` ← ۴۰۹ `FLEET_SUSPENDED`.

### ۸.۳ Identity: ساختن کاربر راننده
مدیر ناوگان شماره می‌دهد و ممکن است این شماره هنوز کاربر Identity نباشد. در `Identity.Contracts`:
```csharp
public interface IUserProvisioning
{
    /// Finds or creates an active user for a normalized phone. Never revives a deleted or banned user (returns an error).
    Task<Result<Guid>> EnsureUserAsync(PhoneNumber phone, CancellationToken ct);
}
```
کاربر حذف‌شده یا بن‌شده ← خطای `PHONE_UNAVAILABLE` (۴۰۹) بدون توضیح بیشتر.

### ۸.۴ endpointهای `/f` (همه با `Policies.FleetManager`)
پیش‌نویس قرارداد را در `docs/contracts/dokoon-fleet-openapi.draft.yaml` بنویس (OpenAPI 3.1، مثل قرارداد رستوران، انگلیسی). **دقیقاً همین‌ها، نه بیشتر:**

| مسیر | پیام | رفتار |
|---|---|---|
| `GET /v1/f/me` | `GetFleetQuery` | `{id, name, type: taxi\|motor_team, status: active\|suspended, drivers: {total, active}}` |
| `GET /v1/f/drivers?cursor=&limit=&active=` | `ListFleetDriversQuery` | `CursorPage<FleetDriver>`، جدیدترین اول؛ `FleetDriver = {id, name, phoneMasked, vehicleType, active, addedAt}`. `phoneMasked` به شکل `0912***4567`. |
| `POST /v1/f/drivers` | `AddFleetDriverCommand` | `{name, phone, vehicleType?}` ← ۲۰۱ `FleetDriver`. شماره با `PhoneNumber` نرمال شود (ارقام فارسی هم). خطاها: بخش ۸.۱ و ۸.۳. rate-limit سیاست تازه‌ی `fleet-write` (۶۰ در ساعت). |
| `PATCH /v1/f/drivers/{id}` | `UpdateFleetDriverCommand` | `{active?, name?}`؛ بدنه‌ی خالی ۴۲۲. فقط راننده‌ی **همین** ناوگان (وگرنه ۴۰۴، نه ۴۰۳، تا وجود راننده‌ی ناوگان دیگر لو نرود). Returns HTTP 200 with the updated FleetDriver. Deactivation returns active: false. |

- هیچ endpoint تحویل یا مالی در `/f` نیست؛ آن‌ها مال E7 و E10‌اند.
- شناسه‌ی ناوگان **هرگز** از کلاینت نمی‌آید؛ همیشه از `ManagerUserId` نشست.

### ۸.۵ پیک‌ها
- `/c/auth/verify` برای راننده‌ی ناوگان `status: approved` (یا `suspended` اگر غیرفعال یا ناوگانش معلق است).
- `/c/me` برای راننده‌ی ناوگان: `docs: []`. فیلد `fleet` در قرارداد نیست؛ اضافه‌اش نکن (بخش ۱۳).
- `ICourierDirectory.CanWorkAsync` برای راننده‌ی ناوگان: `IsActiveInFleet && fleet.Status == Active`.

### ۸.۶ تست‌ها
- `Onboarding.Tests/Domain/FleetTests.cs`: افزودن، تکراری، ناوگان دیگر، پیک مستقل، ناوگان معلق، سقف.
- `Identity.HttpTests/FleetSignInTests.cs`: مدیر ← ۲۰۰ و نشست؛ غیرمدیر با کد درست ← ۴۰۳ بدون نشست و بدون کوکی؛ کد غلط ← همان پاسخ کد غلط معمولی؛ `request` برای غیرمدیر هم ۲۰۴؛ حالت کوکی وب.
- `Api.IntegrationTests/Onboarding/FleetDriverTests.cs`: افزودن ← راننده با همان شماره وارد اپ پیک می‌شود و `approved` می‌گیرد؛ غیرفعال کردن ← نشست پیک او ۴۰۱ می‌شود ولی نشست مشتری‌اش سالم می‌ماند؛ PATCH راننده‌ی ناوگان دیگر ← ۴۰۴؛ نشست پیک روی `/f` ← ۴۰۳.
- `Api.Tests`: پیش‌نویس `/f` با endpointها می‌خواند (اگر ContractTests فقط فایل‌های lock را می‌شناسد، یک تست ساده بنویس که هر مسیر پیش‌نویس در OpenAPI تولیدشده‌ی بک‌اند وجود دارد).

---

## ۹. T5 — B-31 تغییر شبا (KAN-47)

### ۹.۱ دامنه
- **`ShebaChangeRequest`** (جدول `sheba_change_requests`): `Id`، `UserId`، `Kind` (`Restaurant`/`Courier`)، `NewSheba`، `Status` (`Pending`، `Approved`، `Rejected`)، `RequestedAt`، `DecidedAt?`.
- یک درخواست `Pending` در هر زمان برای هر `(UserId, Kind)` (ایندکس یکتای partial). دومی ← ۴۰۹ `SHEBA_CHANGE_PENDING`.
- شبای تازه برابر شبای فعلی ← ۴۲۲ `SHEBA_UNCHANGED`.
- `Approve` شبای `RestaurantApplication` یا `Courier` را عوض می‌کند (برای E11 و تست؛ بی endpoint).
- **راننده‌ی ناوگان شبا ندارد** (تسویه‌اش با ناوگان است) ← ۴۰۳ `FLEET_DRIVER_NO_SHEBA`.

### ۹.۲ endpointها
یادداشت‌های ۲۸ و ۳۵ فرانت را می‌پذیریم: کد تازه **به شماره‌ی خود حساب** فرستاده می‌شود و کلاینت شماره نمی‌فرستد.

| مسیر | پیام | رفتار |
|---|---|---|
| `POST /v1/r/me/sheba-change/otp` | `RequestShebaChangeOtpCommand(Restaurant)` | بدون بدنه. `IStepUpOtp.RequestAsync(userId, ShebaChange, ...)` ← ۲۰۰ `{resendAfterSec, codeLength}`. rate-limit `otp`. فقط اگر درخواست ثبت‌نام `Active` است (`NOT_REGISTERED` ۴۰۹). |
| `POST /v1/r/me/sheba-change` | `RequestShebaChangeCommand(Restaurant)` | `{sheba, otpCode}`. اول `Sheba.Create`، بعد `IStepUpOtp.ConfirmAsync` (کد غلط ← `OTP_INVALID` ۴۲۲، **همان** کدی که ورود برمی‌گرداند)، بعد درخواست. ۲۰۲. |
| `POST /v1/c/sheba-change/otp` | همان با `Courier` | فقط پیک مستقل `Approved`. |
| `POST /v1/c/sheba-change` | همان با `Courier` | قرارداد فعلی بدنه ندارد؛ ما `{sheba, otpCode}` می‌خواهیم (یادداشت ۳۵). |

- **ترتیب در handler مهم است:** اگر اول کد را مصرف کنی و بعد شبا غلط باشد، کاربر کدش را از دست داده است. پس: اعتبارسنجی شبا ← چک «درخواست باز نداشتن» ← تأیید کد ← ذخیره، همه در یک تراکنش.
- لاگ حسابرسی (Audit در BuildingBlocks): «درخواست تغییر شبا ثبت شد» با `userId` و نوع، **بدون** شبا.
- `/r/me` ← `pendingShebaChange: true` (از `IRestaurantPayoutInfo`).

For both Sheba step-up surfaces, OTP_INVALID and OTP_EXPIRED map to HTTP 422. OTP_TOO_MANY_ATTEMPTS maps to HTTP 429. HTTP 401 remains the session-authentication signal.

### ۹.۳ تست‌ها
- `Onboarding.Tests/Domain/ShebaChangeRequestTests.cs`.
- `Api.IntegrationTests/Onboarding/ShebaChangeTests.cs`: مسیر کامل رستوران و پیک؛ کد ورود (purpose دیگر) رد می‌شود؛ درخواست دوم ← ۴۰۹؛ شبای غلط کد را مصرف نمی‌کند (بعدش با همان کد و شبای درست ۲۰۲)؛ راننده‌ی ناوگان ← ۴۰۳؛ شبای کامل در هیچ پاسخ و لاگی نیست.

---

## ۱۰. seed توسعه (T6، KAN-9)

**هدف تصمیم ۲ مالک:** چند تأییدشده و چند تأییدنشده، تا پنل‌ها و اپ‌ها همه‌ی حالت‌ها را نشان بدهند. فایل `deploy/db/seed/onboarding-dev.json` و بارگذاری در `scripts/seed-dev.sh` (یک تراکنش، idempotent با `ON CONFLICT DO NOTHING`، مثل seed کاتالوگ). همه‌ی نام‌ها ASCII؛ کد OTP توسعه ۱۲۳۴.

| شماره | نقش | حالت |
|---|---|---|
| `09120000001..03` | مدیر رستوران‌های فعلی seed کاتالوگ | درخواست `Active` با شبای معتبر و همه‌ی مدارک `Approved` |
| `09120000011` | رستوران | `pending` (مدارک فرستاده و `Waiting`) + رستوران `Pending` در Catalog |
| `09120000012` | رستوران | `needs_docs` (یک مدرک اجباری نفرستاده) |
| `09120000013` | رستوران | `rejected` با دلیل `Blurry business license photo` |
| `09120000014` | رستوران | هیچ (`new`؛ برای آزمودن ویزارد) |
| `09130000001` | پیک مستقل موتوری | `approved`، گواهی‌نامه ۲۰ روز دیگر منقضی می‌شود (هشدار ۳۰ روزه) |
| `09130000002` | پیک مستقل | `pending`، مدارک `Waiting` |
| `09130000003` | پیک مستقل | `rejected` با دلیل |
| `09130000004` | پیک مستقل ماشینی | `approved`، کارت ماشین **منقضی‌شده** (فقط هشدار؛ باید بتواند کار کند) |
| `09130000005` | پیک مستقل | `approved` و یک درخواست تغییر شبای `Pending` |
| `09130000009` | — | هیچ (`new`) |
| `09140000001` | مدیر ناوگان تاکسی `Dev Taxi` (`active`) | راننده‌ها: `09140000011` فعال (ماشین)، `09140000012` غیرفعال |
| `09140000002` | مدیر ناوگان `Dev Motor Team` (`active`) | راننده: `09140000021` فعال (موتور) |
| `09140000003` | مدیر ناوگان `Dev Paused Fleet` (`suspended`) | راننده: `09140000031` (باید `suspended` ببیند) |

- **doc typeها** هم در seed (چون جدول خالی است):
  - رستوران: `business-license` (اجباری، registration)، `owner-national-id-card` (اجباری، registration)، `health-permit` (اختیاری، later).
  - پیک: `national-id-card`، `driving-license`، `vehicle-card` (کارت ماشین یا موتور)، `criminal-record` (همه اجباری، registration).
  - برچسب‌ها فارسی‌اند و **فقط در فایل JSON** می‌آیند (فایل داده است، نه کد؛ `scripts/verify-repo.sh` را اجرا کن و اگر فایل‌های JSON را برای حرف فارسی چک می‌کند، برچسب‌ها را با `\u` escape بنویس).
  - **production:** این doc typeها از پنل ادمین (B-56) یا یک SQL یک‌باره در runbook می‌آیند. در `deploy/` یادداشتش را بگذار.
- مدارک seed به upload واقعی نیاز دارند: برای هر کدام یک ردیف `media.uploads` با یک کلید ثابت و یک عکس کوچک در bucket توسعه. اگر ساختن عکس در seed سخت است، seed یک PNG یک‌پیکسلی را با `mc`/`aws s3 cp` در bucket می‌گذارد؛ ببین `scripts/setup-dev.sh` bucket را چطور می‌سازد.
- **تست:** `RepoTests/OnboardingSeedTests.cs` (مثل `CatalogSeedTests`): JSON معتبر است، شماره‌ها یکتا، هر شبا و کد ملی چک‌سام درست دارد، و هر وضعیت جدول بالا حداقل یک بار هست.
- **k6:** `perf/k6/onboarding/registration-status.js`، `courier-me.js`، `fleet-drivers.js` با آستانه‌ی p95 (پیشنهاد ۳۰۰ms برای خواندن، ۶۰۰ms برای نوشتن؛ مقدار نهایی را به مالک گزارش بده). آپلود را در k6 نزن.

---

## ۱۱. قواعد سراسری E5 (برای همه‌ی تسک‌ها)

1. **کدهای خطا** (پایدار، در `OnboardingErrors`، پیام انگلیسی):
   `ALREADY_REGISTERED` (۴۰۹)، `NOT_REGISTERED` (۴۰۹)، `OUT_OF_ZONE` (۴۲۲، همان کد Geo)، `SHEBA_INVALID` (۴۲۲)، `SHEBA_UNCHANGED` (۴۲۲)، `SHEBA_CHANGE_PENDING` (۴۰۹)، `NATIONAL_ID_INVALID` (۴۲۲)، `DOC_TYPE_UNKNOWN` (۴۲۲)، `UPLOAD_NOT_FOUND` (۴۲۲)، `FLEET_DRIVER_NO_DOCUMENTS` (۴۰۳)، `FLEET_DRIVER_NO_SHEBA` (۴۰۳)، `NOT_FLEET_MANAGER` (۴۰۳)، `FLEET_SUSPENDED` (۴۰۹)، `FLEET_DRIVER_LIMIT` (۴۰۹)، `DRIVER_EXISTS` (۴۰۹)، `DRIVER_IN_OTHER_FLEET` (۴۰۹)، `PHONE_IS_INDEPENDENT_COURIER` (۴۰۹)، `PHONE_UNAVAILABLE` (۴۰۹).
2. **داده‌ی حساس:** شبا، کد ملی، شماره‌ی موبایل و پلاک **هرگز** در لاگ نیستند. `SensitivePropertyMasker` را چک کن که نام پراپرتی‌های `Sheba`، `NationalId`، `Plate` را بشناسد؛ اگر نمی‌شناسد اضافه کن و تستش را بنویس. در پاسخ‌ها شبا و کد ملی همیشه ماسک‌شده‌اند، جز `phone` خود پیک در `/c/me`.
3. **ذخیره‌ی شبا:** متن کامل در ستون معمولی ذخیره می‌شود چون مالی (E10) برای واریز به آن نیاز دارد. رمزنگاری ستونی در بخش ۱۵ (تصمیم باز) آمده است.
4. **مجوز:** هر endpoint policy صریح دارد (`Restaurant`، `Courier`، `FleetManager`). هیچ شناسه‌ی مالک (رستوران، ناوگان، پیک) از کلاینت گرفته نمی‌شود؛ همیشه از نشست.
5. **rate-limit:** سیاست‌های تازه در `RateLimitPolicies`: `registration` (۵ در ساعت برای هر کاربر)، `fleet-write` (۶۰ در ساعت). آپلود همان `upload`؛ OTP همان `otp`.
6. **هم‌زمانی:** `xmin` روی `restaurant_applications`، `couriers`، `fleets`. تعارض ← `ConcurrencyConflictException` ← ۴۰۹ (سیم‌کشی موجود در `Program.cs`).
7. **صفحه‌بندی:** هر فهرستی که رشد می‌کند (`/f/drivers`) cursor دارد. `/r/doc-types` و `/c/doc-types` معاف‌اند (فهرست `KnownExempt` در `PagingGuardRailTests`).
8. **مستند Scalar:** summary، description، مثال، و پاسخ‌های ۴۰۱/۴۰۳/۴۰۴/۴۰۹/۴۲۲/۴۲۹ برای هر endpoint.
9. **زمان و شناسه:** فقط `TimeProvider` و `Ids.New()`.

---

## ۱۲. گیرها (از E3 و E4 یاد گرفته‌ایم)

- `dotnet build` را هر بار برای یک پروژه یا کل solution بزن، نه چند پروژه با هم.
- EF: `dotnet ef migrations add <Name> -p src/Modules/Onboarding/Dokoon.Modules.Onboarding.Infrastructure -s src/Bootstrapper/Dokoon.Api -c OnboardingDbContext -o Persistence/Migrations`.
- migration با role مالک اجرا می‌شود و اپ فقط DML دارد؛ در migration `GRANT` برای role اپ لازم نیست اگر قالب ماژول آن را خودکار می‌کند (Catalog را ببین).
- رویداد outbox **بعد از commit** فرستاده می‌شود؛ پس در تست یکپارچه برای دیدن اثر رویداد در Catalog یا Identity باید منتظر dispatcher بمانی. ببین تست‌های `DeleteCatalogSearchHistory` چطور منتظر می‌مانند و همان را تکرار کن. `Task.Delay` ثابت نگذار.
- `dotnet format` قبل از هر commit؛ `bash scripts/verify-repo.sh` بعد از هر فایل تازه (حرف فارسی در کد).
- multipart در Minimal API: `IFormFile` را در endpoint bind کن و فقط `OpenReadStream()` و `Length` را به command بده. `IFormFile` را به Application نبر (وابستگی به ASP.NET).

---

## ۱۳. یادداشت برای فرانت (مالک می‌فرستد؛ ما PR نمی‌دهیم)

1. `RestaurantAuth.status` و `RegistrationStatus.status`: مقدار `new` (یادداشت ۲۶ خودشان).
2. `/r/registration`، `/r/docs`، `/c/registration`، `/c/documents/{type}` نشست می‌خواهند (`security: []` حذف شود).
3. `DocType.uploaded` در `/r/doc-types` حالا واقعی است.
4. پیک: `Me.status` مقدارهای `new` و `rejected` (یادداشت ۳۱) و `Me.docs[].status = bad` برای مدرکِ نفرستاده. `expiresAt` برای هشدار؛ مدرک منقضی `ok` می‌ماند.
5. پیک: `POST /c/registration` فیلد اختیاری `vehicleType` (`motorcycle` | `car`).
6. شبا: `POST /r/me/sheba-change/otp` و `POST /c/sheba-change/otp` (بدون بدنه، پاسخ `{resendAfterSec, codeLength}`)؛ بدنه‌ی `POST /c/sheba-change` = `{sheba, otpCode}` (یادداشت‌های ۲۸ و ۳۵).
7. راننده‌ی ناوگان در `/c/doc-types` فهرست خالی می‌گیرد و هیچ مدرکی نمی‌فرستد.
8. پیش‌نویس `/f` در `docs/contracts/dokoon-fleet-openapi.draft.yaml` بک‌اند است؛ پنل ناوگان هنوز فرانت ندارد.

Frontend handling for Sheba step-up. HTTP 422 with OTP_INVALID or OTP_EXPIRED leaves the session active. HTTP 429 with OTP_TOO_MANY_ATTEMPTS means the challenge is locked. HTTP 401 signals an authentication failure.

---

## ۱۴. Rulings

1. 2026-12-11. The test worktree was created at `92afe5a`. The stack uses `ed2adb2` from `docs/KAN-9-KAN-10-plans` so the committed plan is its base.
2. 2026-12-11. The pinned restaurant contract marks registration anonymous and omits `new`. The tests require a verified restaurant session and assert `new` before validating the response against the pinned schema with a substituted allowed enum value. The courier contract also omits `new` and `rejected`. When can the frontend contracts add the planned enums and session requirements?
3. 2026-12-11. The existing Identity stand-in returns `pending`; the Red stack keeps it until the executor implements the status query. T2 and T3 change fresh-account expectations alongside their respective endpoint tests. Should the actual adapter cut over in T1 before either status query has a persisted model?
4. 2026-12-11. The Catalog `/r/me` DTO has no registration status field. The pending-profile test verifies pending status in Catalog storage, the masked payout in `/r/me`, and the discovery response for a customer. Is a separate profile status field intended?
5. 2026-12-12. Bearer and courier login retain their existing responses. Sheba step-up returns HTTP 422 for OTP_INVALID and OTP_EXPIRED, and HTTP 429 for OTP_TOO_MANY_ATTEMPTS. This keeps OTP errors from being treated as session expiry. The 60-second resend cooldown is per phone and purpose. The hourly phone, IP and device budgets are shared across purposes.
6. 2026-12-12. The keyed Content creation API accepts images up to 5 MB. The executor must retire the old PDF and 20 MB DocType.Create overload once callers move to the keyed API.
7. 2026-12-12. Fleet capacity returns FLEET_DRIVER_LIMIT with HTTP 409. PATCH returns HTTP 200 with the updated FleetDriver body. A deactivated driver has active set to false.
8. 2026-12-11. Development seed expiry uses day offsets so the 20-day and expired scenarios stay reproducible when the loader is written. Test fixtures seed their own data. The JSON uses escapes for localized labels. Should the executor keep the relative offset shape in the loader?
9. 2026-12-11. Docker-dependent cases were compiled when the build completed and reviewed against the repository fixtures. The Docker-dependent count is unrun and needs CI verification. Which CI run should serve as the first integration baseline?

10. 2026-12-12. Documents are valid through ExpiresAt. Send the expired notice on the following day. When scanning skips earlier thresholds, emit the current notice and preserve approval statuses.

### Red-test counts

The totals count new cases on each branch, including theory rows and passing guard cases. Docker-dependent cases were reviewed against their fixtures and are listed separately. Changed assertions in the existing Identity suites are listed below and excluded from the new-case totals.

| Branch | Verified red locally / total | Not run (needs Docker, verify in CI) |
|---|---:|---:|
| T1 `feature/KAN-9-e5-groundwork` | 28 / 45 | 13 |
| T2 `feature/KAN-44-restaurant-registration` | 11 / 26 | 15 |
| T3 `feature/KAN-45-courier-registration` | 12 / 20 | 8 |
| T4 `feature/KAN-46-fleets` | 8 / 18 | 10 |
| T5 `feature/KAN-47-sheba-change` | 6 / 20 | 14 |
| T6 `feature/KAN-9-e5-seed` | 1 / 4 | 0 |

T1 extends the migration bundle and sensitive-property theories. The Sheba and national ID masking cases pass with the existing masker. The plate case requires E5 behavior. T2 changes fresh restaurant status in the bearer test, site cookie test and auth contract test. T3 changes fresh courier status in the cookie test and auth contract test. Those five changed Identity cases also need CI verification.

The production files marked `TDD skeleton (E5)` define the signatures used by the tests. The initial Onboarding migration contains the module's outbox and inbox. The feature routes, persistence model changes and seed loader are for the executor.

---

## ۱۵. تصمیم‌های باز (پشت interface با پیش‌فرض؛ از مالک بپرس، بی‌صدا تصمیم نگیر)

1. **PDF برای مدارک:** Media فقط عکس می‌گیرد. اگر مدرک PDF لازم شد، Media باید PDF را بی بازپردازش ولی با بررسی magic byte و حداکثر حجم بپذیرد.
2. **رمزنگاری ستونی شبا و کد ملی** (مثلاً با Data Protection). پیش‌فرض: ذخیره‌ی ساده با ماسک در خروجی و لاگ.
3. **قالب پلاک** (ایرانی موتور/ماشین). پیش‌فرض: متن آزاد ۴..۲۰.
4. **سقف راننده‌ی هر ناوگان.** پیش‌فرض ۵۰۰.
5. **آستانه‌های هشدار انقضا.** پیش‌فرض ۳۰ و ۷ روز و روز انقضا.
6. **تأیید ادمین:** E11. تا آن موقع فقط seed.

---

## ۱۶. چک‌لیست پایان هر برانچ (Definition of Done)

- [ ] تست‌ها اول نوشته و قرمز دیده شدند؛ حالا سبزند و هیچ تستی skip نشده.
- [ ] Domain بدون وابستگی؛ Application بدون EF/Web؛ entity بیرون از Application نمی‌رود (DTO + Mapperly).
- [ ] هر request validator دارد؛ هر endpoint policy، rate-limit، `Produces` و مستند Scalar دارد.
- [ ] هیچ حرف فارسی در کد؛ هیچ راز؛ هیچ داده‌ی حساس در لاگ.
- [ ] migration تازه در `ApiStackFixture` و Dockerfile.
- [ ] k6 برای endpointهای تازه (یا یادداشت چرا نه).
- [ ] `bash scripts/pre-pr.sh` سبز؛ بعد از باز کردن PR، `gh pr checks` سبز.
- [ ] commit با Conventional Commits و کلید Jira، مثل `feat(onboarding): add restaurant registration (KAN-44)`.
