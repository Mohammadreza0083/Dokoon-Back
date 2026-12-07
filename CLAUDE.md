# قوانین کار روی بک‌اند دکون

این فایل برای هر مدل یا همکاری است که روی این مخزن کد می‌نویسد. سند طراحی: `docs/superpowers/specs/2026-11-27-dokoon-backend-design.md`، فهرست تسک‌ها: `docs/TASKS-BACKEND.md`، طرح‌های اجرایی: `docs/superpowers/plans/`.

## معماری (الزامی)
1. **CQRS با mediator.** هر use case یک `ICommand<Result<T>>` یا `IQuery<Result<T>>` در لایه‌ی Application است با handler و validator خودش (کتابخانه‌ی `Mediator` با مجوز MIT؛ **MediatR نصب نشود**، پولی است).
2. **endpoint لاغر.** هر endpoint فقط: DTO را bind می‌کند ← یک command/query می‌فرستد (`ISender.Send`) ← `Result` را با `ToHttpResult`/`ToProblem` به HTTP نگاشت می‌کند. هیچ منطق کسب‌وکار، دسترسی داده، `DbContext`، اعتبارسنجی یا `if` تصمیم‌گیر داخل endpoint نیست. تست معماری `Endpoint_layers_only_talk_to_the_application_layer` این را می‌شکند.
3. **مرز ماژول.** ماژول‌ها فقط به `*.Contracts` همدیگر ارجاع می‌دهند؛ schema و `DbContext` جدا؛ بدون FK بین schemaها.
4. **لایه‌ها.** Domain به هیچ فریم‌ورکی وابسته نیست؛ Application به Infrastructure/Web/EF وابسته نیست؛ entity از Application بیرون نمی‌رود (DTO + Mapperly).
5. **خطا.** خطای کسب‌وکار `Result`/`Error` است، نه exception. کدهای خطا همان کدهای قرارداد OpenAPI.
6. **validator برای هر request** که ورودی دارد (تست guard-rail).

## روش کار
- **TDD:** اول تست، دیدن قرمز، بعد کد. تست واحد دامنه + تست handler + تست یکپارچه با Testcontainers + تست HTTP/قرارداد برای endpointها.
- هر تسک = برانچ `feature/KAN-<n>-<short-name>` در worktree جدا زیر `.worktrees/` + PR جدا؛ توقف برای بازبینی مالک.
- Conventional Commits به انگلیسی با کلید Jira: `feat(identity): add otp challenge (KAN-27)`.
- **قبل از باز کردن یا به‌روز کردن هر PR:** `bash scripts/pre-pr.sh` (همان چک‌های CI: بهداشت، format، build با `-warnaserror`، اسکن پکیج، همه‌ی تست‌ها شامل قرارداد؛ با `--image` ساخت ایمیج‌ها هم). بعد از باز کردن PR تا سبز شدنِ `gh pr checks` کار تمام نیست؛ CI قرمز (حتی روی `main`) اول درست می‌شود.
- build بدون هیچ هشدار (`TreatWarningsAsErrors`)؛ همه‌ی تست‌ها و `scripts/verify-repo.sh` سبز.

## ممنوع‌ها
- **هیچ حرف فارسی در کد** (کامنت، رشته، پیام خطا، تست). ارقام فارسی در داده‌ی تست به شکل escape مثل `\u06F1` نوشته شود. سندهای `.md` فارسی‌اند.
- هیچ راز، کلید یا رمز در کد، تنظیمات، ایمیج یا لاگ. فقط env؛ `.env.example` فقط `CHANGE_ME`.
- پکیج‌های پولی: FluentAssertions ← Shouldly، AutoMapper ← Mapperly، MediatR ← Mediator. نسخه‌ی پکیج فقط در `Directory.Packages.props`؛ مجوز MIT/Apache/BSD قبل از افزودن بررسی شود.
- Exception approved by the owner: Hangfire (LGPL v3), used unmodified from NuGet.
- زمان فقط از `TimeProvider` تزریق‌شده؛ شناسه `Ids.New()` (UUIDv7)؛ هیچ `DateTime.Now`.
- لاگ بدون داده‌ی حساس (موبایل، کد OTP، توکن، آدرس).
- تصمیم‌های «تصمیم لازم» بی‌صدا گرفته نشود: پشت interface با پیاده‌سازی fake بماند و از مالک پرسیده شود.

## امنیت
baseline امنیتی مالک (اسکیل `dotnet-security`) برای هر endpoint، احراز هویت، توکن، OTP، آپلود و تنظیمات الزامی است: deny-by-default، policy صریح، rate-limit، مقایسه‌ی زمان-ثابت، hash برای هر رازی که ذخیره می‌شود.
