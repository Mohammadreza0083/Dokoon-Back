# E0 Foundation (پایه) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** پایه‌ی بک‌اند دکون (Epic E0 = KAN-4، تسک‌های B-01..B-10) طوری ساخته شود که Epic E1 فقط ماژول اضافه کند و هیچ چیز پایه‌ای را از نو تصمیم نگیرد.

**Architecture:** Modular Monolith روی .NET 10 Minimal API. `Dokoon.Api` (host) ماژول‌ها را از طریق `IModule` بار می‌کند و همه‌ی مسیرهای قرارداد را زیر گروه `/v1` می‌گذارد. BuildingBlocks چهار پروژه است (SharedKernel / Application / Infrastructure / Web)؛ هر ماژول DbContext و schema جدا دارد. خطاها `Result<T>` هستند و در لبه‌ی HTTP به ProblemDetails با `{code, message, details}` تبدیل می‌شوند.

**Tech Stack:** .NET 10 (SDK 10.0.403)، Mediator (martinothamar، MIT) v3، FluentValidation، Mapperly، EF Core 10 + Npgsql + NetTopologySuite + EFCore.NamingConventions، Serilog (+ Grafana.Loki sink)، Microsoft.AspNetCore.OpenApi + Scalar.AspNetCore، xUnit v3، Shouldly، NSubstitute، Testcontainers، NetArchTest.Rules، YamlDotNet، JsonSchema.Net، Microsoft.Extensions.Diagnostics.Testing، Microsoft.Extensions.TimeProvider.Testing، k6، gitleaks، actionlint.

**Spec:** `docs/superpowers/specs/2026-11-27-dokoon-backend-design.md` + جدول E0 در `docs/TASKS-BACKEND.md` + baseline امنیتی مالک (اسکیل `dotnet-security`، قانون‌های ۱..۲۰).

## اصلاحیه (۲۰۲۶-۱۱-۲۸) — بر همه‌ی متن زیر مقدم است
- **تصمیم مالک (ذخیره‌ساز):** ایمیج MinIO دیگر قابل دریافت نیست؛ در compose به‌جای آن **SeaweedFS** (سرویس `storage`، S3-سازگار) استفاده می‌شود. کد فقط به API استاندارد S3 تکیه می‌کند.
- **دستور مالک (CQRS و endpoint لاغر):** هر endpoint یا کنترلر فقط DTO را می‌گیرد، یک command یا query را با mediator می‌فرستد و `Result` را به HTTP نگاشت می‌کند. هیچ منطق، دسترسی داده یا اعتبارسنجی داخل endpoint نیست. (کتابخانه: `Mediator` با مجوز MIT؛ `MediatR` پولی است.) این قانون از E1 به بعد برای همه‌ی endpointها الزامی است.
- **دستور مالک:** در کد هیچ حرف فارسی نباشد (کامنت، پیام خطا، رشته، تست). ارقام فارسی/عربی تست‌ها به شکل `۰` نوشته می‌شوند. `scripts/verify-repo.sh` این را بررسی می‌کند.
- پیام‌های `CommonErrors` و `PHONE_INVALID` انگلیسی‌اند (به‌جای جدول «پیام‌های فارسی ثابت»).
- **باز:** قرارداد OpenAPI می‌گوید `message` متن فارسی برای کاربر است؛ منبع متن فارسی تصمیم مالک می‌خواهد.

## Global Constraints

- هر تسک = یک برانچ `feature/KAN-<n>-<short-name>` در worktree جدا زیر `.worktrees/` + یک PR؛ بعد از هر PR توقف برای بازبینی مالک. نگاشت: B-01=KAN-17 … B-10=KAN-26.
- کامیت‌ها Conventional Commits به انگلیسی با کلید Jira: `chore(repo): add repository hygiene files (KAN-17)`.
- TDD: قدم «نوشتن تست» و «اجرا و دیدن قرمز» قبل از هر کد. اگر تست به دلیلی غیر از «کد هنوز نیست» قرمز است، اول تست را درست کن.
- `net10.0`، `Nullable=enable`، `TreatWarningsAsErrors=true`، `ImplicitUsings=enable`، `AnalysisLevel=latest-recommended`؛ build بدون هیچ هشدار.
- Central Package Management: هیچ `Version=` داخل csproj نیست؛ نسخه‌ها فقط در `Directory.Packages.props`. هر پکیج جدید: آخرین نسخه‌ی پایدار، مجوز MIT/Apache/BSD (بررسی قبل از افزودن)، بدون advisory باز.
- **FluentAssertions ممنوع** (v8 پولی است) → Shouldly. **AutoMapper ممنوع** → Mapperly. **MediatR ممنوع** (پولی) → Mediator.
- کد، کامنت و نام‌ها انگلیسی؛ پیام‌های خطای کاربر (`message`) فارسی؛ سندها فارسی.
- مسیرهای قرارداد زیر `/v1` (چون `servers.url` قرارداد `https://api.dokoon.example/v1` است). health زیر `/health/live` و `/health/ready` بدون پیشوند نسخه.
- بدنه‌ی خطا: ProblemDetails با extensionهای سطح اول `code` (رشته، الزامی)، `message` (فارسی، الزامی)، `details` (اختیاری، شیء) و `traceId`. هیچ stack trace، نام کلاس یا SQL در بدنه.
- Program هیچ مقداری از `builder.Configuration` را **قبل از** `Build()` نمی‌خواند (WebApplicationFactory تنظیمات تست را هنگام Build اعمال می‌کند)؛ همه‌چیز از `IOptions<T>` با `ValidateOnStart`.
- راه‌اندازی اپ هیچ اتصالی به Postgres/Redis/MinIO باز نمی‌کند (Redis با `abortConnect=false`)؛ فقط `/health/ready` آن‌ها را می‌سنجد. تست‌های `Dokoon.Api.Tests` بدون Docker و بدون دیتابیس اجرا می‌شوند.
- هیچ static logger (`Log.Logger` / bootstrap logger) — Serilog فقط با `AddSerilog((sp, lc) => …ReadFrom.Services(sp))`.
- زمان فقط از `TimeProvider` تزریق‌شده؛ شناسه‌ها `Guid.CreateVersion7()` (ستون `uuid`، در DTO رشته).
- راز فقط از env؛ `.env.example` فقط `CHANGE_ME` یا مقدار غیرحساس. مقادیر تست آشکارا ساختگی (`test-secret`).

### پیام‌های فارسی ثابت (در `CommonErrors`، دقیقاً همین متن)
| code | HTTP | message |
|---|---|---|
| `VALIDATION_FAILED` | 422 | اطلاعات واردشده معتبر نیست. |
| `BAD_REQUEST` | 400 | درخواست نامعتبر است. |
| `UNAUTHORIZED` | 401 | برای ادامه وارد حساب کاربری شوید. |
| `FORBIDDEN` | 403 | اجازه‌ی این کار را ندارید. |
| `NOT_FOUND` | 404 | موردی پیدا نشد. |
| `CONFLICT` | 409 | این درخواست با وضعیت فعلی هم‌خوان نیست. |
| `RATE_LIMITED` | 429 | تعداد درخواست‌ها زیاد است؛ کمی بعد دوباره تلاش کنید. |
| `SERVER_ERROR` | 500 | خطایی رخ داد؛ لطفاً دوباره تلاش کنید. |
| `PHONE_INVALID` | 422 | شماره‌ی موبایل معتبر نیست. |

## Review Focus

1. **بدنه‌ی JSON خراب یا content-type اشتباه** → باید `400` با `code=BAD_REQUEST` بدهد، نه `500` و نه متن exception. تست: B-03 `Malformed_json_returns_bad_request_problem`.
2. **سرور پشت reverse proxy:** اگر IP کلاینت از `X-Forwarded-For` پروکسی مورداعتماد خوانده نشود، همه‌ی کاربران یک بودجه‌ی rate-limit مشترک دارند (یا برعکس، مهاجم با جعل هدر از محدودیت فرار می‌کند). تست: B-08 `RateLimit_partitions_by_forwarded_ip_only_from_trusted_proxy`.
3. **Origin اپ اندروید Capacitor (`https://localhost`):** اگر در allow-list CORS نباشد، هر دو اپ اندروید با CORS می‌شکنند. تست: B-08 `Cors_allows_capacitor_android_origin`. (اگر مالک نخواهد، باید در `decisions.md` ثبت شود.)
4. **پیام سمی در Outbox:** رویدادی که همیشه شکست می‌خورد نباید تا ابد صف را مشغول کند. تست: B-04 `Poison_message_stops_after_max_attempts`.
5. **هدر `X-Correlation-Id` مخرب** (خیلی بلند، CRLF، کاراکتر غیرمجاز) نباید در لاگ/پاسخ تزریق شود. تست: B-06 `Invalid_correlation_id_is_replaced`.

---

## File Structure (پایان E0)

```
backend/
  .editorconfig .gitattributes .gitignore .dockerignore .gitleaks.toml .env.example
  global.json Directory.Build.props Directory.Packages.props Dokoon.slnx
  .githooks/pre-push
  .github/pull_request_template.md
  .github/workflows/{ci.yml, deploy.yml, perf.yml}
  scripts/{verify-repo.sh, setup-dev.sh, fetch-contracts.sh, check-vulnerable.sh}
  contracts/contracts.lock              # repo + commit + paths (the YAMLs themselves are git-ignored)
  templates/dokoon-module/              # `dotnet new dokoon-module`
  src/Bootstrapper/Dokoon.Api/
  src/BuildingBlocks/Dokoon.SharedKernel/
  src/BuildingBlocks/Dokoon.BuildingBlocks.Application/
  src/BuildingBlocks/Dokoon.BuildingBlocks.Infrastructure/
  src/BuildingBlocks/Dokoon.BuildingBlocks.Web/
  tests/Dokoon.SharedKernel.Tests/
  tests/Dokoon.BuildingBlocks.Application.Tests/
  tests/Dokoon.BuildingBlocks.Web.Tests/
  tests/Dokoon.BuildingBlocks.Infrastructure.IntegrationTests/   # Testcontainers
  tests/Dokoon.Api.Tests/                                         # WebApplicationFactory, no DB
  tests/Dokoon.ArchitectureTests/
  tests/Dokoon.ContractTests/
  tests/Dokoon.RepoTests/                                         # Dockerfile/compose/workflow/dashboard checks
  tests/Fixtures/Sample/Dokoon.Modules.Sample.{Domain,Application,Infrastructure,Endpoints,Contracts}/
  deploy/{docker-compose.yml, db/init/01-roles.sh, db/init/sql/roles.sql, loki/loki.yml, grafana/provisioning/**, grafana/dashboards/api-overview.json}
  perf/k6/{lib/*.js, smoke/health.js, selftest/lib.test.js}
  Dockerfile
  docs/ci-self-hosted-runner.md
```

---

### Task B-01 (KAN-17): بهداشت مخزن

**Files:**
- Create: `.gitignore`, `.dockerignore`, `.gitattributes`, `.editorconfig`, `global.json`, `Directory.Build.props`, `Directory.Packages.props`, `.env.example`, `.gitleaks.toml`, `.githooks/pre-push`, `.github/pull_request_template.md`, `scripts/setup-dev.sh`
- Test: `scripts/verify-repo.sh`

**Interfaces:**
- Produces: `scripts/verify-repo.sh` (exit 0 = سالم) که CI در B-09 اجرا می‌کند؛ `Directory.Build.props` که همه‌ی پروژه‌ها به ارث می‌برند؛ hook `pre-push` که `gitleaks` را (باینری یا `docker run zricethezav/gitleaks`) روی کامیت‌های در حال push اجرا می‌کند.

- [ ] **Step 1: Write the failing test** — `scripts/verify-repo.sh`

```bash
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

for p in .env .git '**/bin' '**/obj' tests .worktrees; do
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
         DOKOON_APP_PASSWORD REDIS_PASSWORD MINIO_ROOT_USER MINIO_ROOT_PASSWORD GRAFANA_ADMIN_PASSWORD Serilog__LokiUrl; do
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

echo "failures: $fail"
exit $fail
```

- [ ] **Step 2: Run it to verify it fails**

Run: `bash scripts/verify-repo.sh`
Expected: FAIL، تقریباً همه‌ی خط‌ها `FAIL` و `failures:` بزرگ‌تر از صفر.

- [ ] **Step 3: Create the hygiene files**

- `.gitignore`: قالب `dotnet new gitignore` + `.env`، `.env.*`، `!.env.example`، `.worktrees/`، `contracts/*.yaml`، `graphify-out/`، `perf/k6/results/`.
- `.dockerignore`: دقیقاً خطوط `.env`، `.git`، `**/bin`، `**/obj`، `tests`، `.worktrees` (+ `perf`، `docs`، `*.md`).
- `Directory.Build.props`: مقادیر Global Constraints + `<GenerateDocumentationFile>true</GenerateDocumentationFile>`، `<NoWarn>$(NoWarn);CS1591</NoWarn>` به‌جز پروژه‌هایی که نامشان با `.Endpoints` یا `Dokoon.Api` تمام می‌شود (شرط MSBuild روی `$(MSBuildProjectName)`)، `<InvariantGlobalization>true</InvariantGlobalization>`، `<Deterministic>true</Deterministic>`.
- `global.json`: `{"sdk":{"version":"10.0.403","rollForward":"latestFeature"}}`.
- `.env.example`: همه‌ی کلیدهای چک‌شده؛ رازها `CHANGE_ME`؛ connection stringها (که رمز داخلشان است) مقدار `CHANGE_ME` دارند و شکل نمونه‌شان فقط در یک کامنت بالای خط می‌آید (`# Host=postgis;Port=5432;Database=dokoon;Username=dokoon_app;Password=<app password>`).
- `.githooks/pre-push`: `set -euo pipefail`؛ برای هر خط stdin (`local_ref local_sha remote_ref remote_sha`) اگر `remote_sha` صفر است کل تاریخچه‌ی برانچ، وگرنه `remote_sha..local_sha` را با `gitleaks git --log-opts=...` اسکن کن؛ اگر باینری نیست با `docker run --rm -v "$PWD:/repo" zricethezav/gitleaks:<pinned>`؛ اگر هیچ‌کدام نیست → exit 1 با پیام (fail closed).
- `scripts/setup-dev.sh`: `git config core.hooksPath .githooks` + `chmod +x .githooks/*`.
- قالب PR: فیلد کلید Jira، چک‌لیست DoD نُه‌گانه‌ی `TASKS-BACKEND.md` (TDD red→green، gitleaks، …).
- `.gitleaks.toml`: `[extend] useDefault = true` + allowlist فقط برای `tests/**/TestSettings.cs` در صورت نیاز.
- `git update-index --chmod=+x .githooks/pre-push scripts/*.sh` (روی ویندوز).

- [ ] **Step 4: Run test to verify it passes**

Run: `bash scripts/verify-repo.sh` → Expected: `failures: 0`، exit 0.
Run: `bash scripts/setup-dev.sh && git config core.hooksPath` → Expected: `.githooks`.

- [ ] **Step 5: Commit** — `chore(repo): add repository hygiene and pre-push secret scan (KAN-17)`

---

### Task B-02 (KAN-18): اسکلت Solution، SharedKernel، قالب ماژول، تست معماری

**Files:**
- Create: `Dokoon.slnx`؛ پنج پروژه‌ی `src/**` (Api = `web`، بقیه `classlib`)؛ `templates/dokoon-module/**` (template با `sourceName: "ModuleName"`)؛ ماژول نمونه `tests/Fixtures/Sample/**` ساخته‌شده با همان template.
- Create in SharedKernel: `Result.cs`، `Error.cs`، `ErrorKind.cs`، `CommonErrors.cs`، `Entity.cs`، `AggregateRoot.cs`، `IDomainEvent.cs`، `Money.cs`، `PhoneNumber.cs`، `Ids.cs`
- Create in Web: `IModule.cs`
- Test: `tests/Dokoon.SharedKernel.Tests/*.cs`، `tests/Dokoon.ArchitectureTests/*.cs`

**Interfaces:**
- Produces (SharedKernel، بدون هیچ وابستگی پکیجی):
  - `public enum ErrorKind { Validation, NotFound, Conflict, Unauthorized, Forbidden, RateLimited, Unexpected }`
  - `public sealed record Error(string Code, string Message, ErrorKind Kind) { public IReadOnlyDictionary<string, object?>? Details { get; init; } }`
  - `public static class CommonErrors` با `Error NotFound, Unauthorized, Forbidden, Conflict, RateLimited, Server, BadRequest` و `Error Validation(IReadOnlyDictionary<string, string[]> fields)` (Details = `{"fields": fields}`) — متن‌ها از جدول Global Constraints.
  - `public interface IResultBase { bool IsSuccess { get; } bool IsFailure { get; } Error Error { get; } }`
  - `public interface IFailureFactory<TSelf> where TSelf : IFailureFactory<TSelf> { static abstract TSelf Failure(Error error); }`
  - `public readonly record struct Result : IResultBase, IFailureFactory<Result>` با `static Result Success()`؛ `public readonly record struct Result<T> : IResultBase, IFailureFactory<Result<T>>` با `static Success(T)`, `static Failure(Error)`, `T Value` (روی شکست `InvalidOperationException`)، `Error` (روی موفقیت `InvalidOperationException`)، implicit از `T` و از `Error`.
  - `public abstract class Entity<TId> where TId : notnull` (برابری بر اساس نوع + Id)، `public abstract class AggregateRoot<TId> : Entity<TId>` با `protected void Raise(IDomainEvent e)`، `IReadOnlyCollection<IDomainEvent> DomainEvents`، `void ClearDomainEvents()`؛ `public interface IHasDomainEvents` (همان دو عضو) که AggregateRoot پیاده می‌کند.
  - `public interface IDomainEvent { Guid EventId { get; } DateTimeOffset OccurredAt { get; } }`
  - `public readonly record struct Money : IComparable<Money>` با `long Toman`، `static Money Zero`، `static Money FromToman(long)`، `+`، `-`، `* int`، مقایسه‌ها.
  - `public sealed record PhoneNumber` با `string Value` (همیشه `09xxxxxxxxx`)، `static Result<PhoneNumber> Create(string? raw)`، `ToString()` = نسخه‌ی ماسک‌شده `0912***6789`.
  - `public static class Ids { public static Guid New(); }`
  - Value objectها `record` هستند؛ کلاس پایه‌ی `ValueObject` ساخته نمی‌شود (تصمیم: record برابری ساختاری را خودش دارد).
- Produces (Web): `public interface IModule { string Name { get; } void AddServices(IServiceCollection services, IConfiguration configuration); void MapEndpoints(IEndpointRouteBuilder v1); }`
- Produces (ArchitectureTests): `ArchitectureScope.ModuleAssemblies()` و `ModuleReferenceRule.Violations(IEnumerable<(string Assembly, string[] References)>)`؛ B-03 به این پروژه تست اضافه می‌کند.
- ماژول نمونه (فقط تست، در Api ثبت نمی‌شود): `Dokoon.Modules.Sample.Application.GetSample.GetSampleQuery(string Id) : IQuery<Result<SampleDto>>` + `GetSampleQueryValidator` + handler؛ `SampleModule : IModule`.

- [ ] **Step 1: Write the failing tests**

`tests/Dokoon.SharedKernel.Tests/PhoneNumberTests.cs`
```csharp
namespace Dokoon.SharedKernel.Tests;

public sealed class PhoneNumberTests
{
    [Theory]
    [InlineData("09123456789")]
    [InlineData("۰۹۱۲۳۴۵۶۷۸۹")]
    [InlineData("٠٩١٢٣٤٥٦٧٨٩")]
    [InlineData("0912 345 6789")]
    [InlineData("0912-345-6789")]
    [InlineData(" 09123456789 ")]
    [InlineData("+989123456789")]
    [InlineData("00989123456789")]
    public void Create_normalizes_to_canonical_form(string raw)
    {
        var result = PhoneNumber.Create(raw);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Value.ShouldBe("09123456789");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0912345678")]
    [InlineData("091234567890")]
    [InlineData("08123456789")]
    [InlineData("09a23456789")]
    [InlineData("９9123456789")]
    [InlineData("0912345678\n9")]
    public void Create_rejects_invalid_input(string? raw)
    {
        var result = PhoneNumber.Create(raw);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("PHONE_INVALID");
        result.Error.Kind.ShouldBe(ErrorKind.Validation);
        result.Error.Message.ShouldBe("شماره‌ی موبایل معتبر نیست.");
    }

    [Fact]
    public void Create_rejects_oversized_input()
        => PhoneNumber.Create(new string('0', 33)).IsFailure.ShouldBeTrue();

    [Fact]
    public void Equal_after_normalization()
        => PhoneNumber.Create("۰۹۱۲۳۴۵۶۷۸۹").Value.ShouldBe(PhoneNumber.Create("09123456789").Value);

    [Fact]
    public void ToString_is_masked_so_accidental_logging_is_safe()
        => PhoneNumber.Create("09123456789").Value.ToString().ShouldBe("0912***6789");
}
```

`tests/Dokoon.SharedKernel.Tests/MoneyTests.cs`
```csharp
namespace Dokoon.SharedKernel.Tests;

public sealed class MoneyTests
{
    [Fact] public void Holds_whole_toman() => Money.FromToman(1000).Toman.ShouldBe(1000L);
    [Fact] public void Zero_is_zero() => Money.Zero.Toman.ShouldBe(0L);
    [Fact] public void Negative_is_rejected() => Should.Throw<ArgumentOutOfRangeException>(() => Money.FromToman(-1));
    [Fact] public void Adds() => (Money.FromToman(1500) + Money.FromToman(500)).ShouldBe(Money.FromToman(2000));
    [Fact] public void Subtracts() => (Money.FromToman(1500) - Money.FromToman(500)).ShouldBe(Money.FromToman(1000));
    [Fact] public void Subtracting_below_zero_throws() => Should.Throw<InvalidOperationException>(() => Money.FromToman(1) - Money.FromToman(2));
    [Fact] public void Multiplies_by_quantity() => (Money.FromToman(1200) * 3).ShouldBe(Money.FromToman(3600));
    [Fact] public void Negative_quantity_throws() => Should.Throw<ArgumentOutOfRangeException>(() => Money.FromToman(1) * -1);
    [Fact] public void Overflow_throws() => Should.Throw<OverflowException>(() => Money.FromToman(long.MaxValue) + Money.FromToman(1));
    [Fact] public void Compares() => (Money.FromToman(1) < Money.FromToman(2)).ShouldBeTrue();
}
```

`tests/Dokoon.SharedKernel.Tests/ResultTests.cs`
```csharp
namespace Dokoon.SharedKernel.Tests;

public sealed class ResultTests
{
    private static readonly Error SomeError = new("SOME_CODE", "پیام", ErrorKind.Conflict);

    [Fact]
    public void Success_carries_value()
    {
        Result<int> r = 5;
        r.IsSuccess.ShouldBeTrue();
        r.IsFailure.ShouldBeFalse();
        r.Value.ShouldBe(5);
        Should.Throw<InvalidOperationException>(() => r.Error);
    }

    [Fact]
    public void Failure_carries_error_and_hides_value()
    {
        Result<int> r = SomeError;
        r.IsFailure.ShouldBeTrue();
        r.Error.ShouldBe(SomeError);
        Should.Throw<InvalidOperationException>(() => r.Value);
    }

    [Fact]
    public void Non_generic_result_works()
    {
        Result.Success().IsSuccess.ShouldBeTrue();
        Result.Failure(SomeError).Error.Code.ShouldBe("SOME_CODE");
    }

    [Fact]
    public void Failure_can_be_created_generically_through_static_abstract_factory()
    {
        static T Fail<T>(Error e) where T : IFailureFactory<T> => T.Failure(e);

        Fail<Result<string>>(SomeError).Error.ShouldBe(SomeError);
        Fail<Result>(SomeError).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Validation_error_carries_fields_in_details()
    {
        var fields = new Dictionary<string, string[]> { ["phone"] = ["required"] };
        var e = CommonErrors.Validation(fields);

        e.Code.ShouldBe("VALIDATION_FAILED");
        e.Kind.ShouldBe(ErrorKind.Validation);
        e.Message.ShouldBe("اطلاعات واردشده معتبر نیست.");
        e.Details!["fields"].ShouldBe(fields);
    }

    [Theory]
    [InlineData("NOT_FOUND", ErrorKind.NotFound, "موردی پیدا نشد.")]
    [InlineData("UNAUTHORIZED", ErrorKind.Unauthorized, "برای ادامه وارد حساب کاربری شوید.")]
    [InlineData("FORBIDDEN", ErrorKind.Forbidden, "اجازه‌ی این کار را ندارید.")]
    [InlineData("CONFLICT", ErrorKind.Conflict, "این درخواست با وضعیت فعلی هم‌خوان نیست.")]
    [InlineData("RATE_LIMITED", ErrorKind.RateLimited, "تعداد درخواست‌ها زیاد است؛ کمی بعد دوباره تلاش کنید.")]
    [InlineData("SERVER_ERROR", ErrorKind.Unexpected, "خطایی رخ داد؛ لطفاً دوباره تلاش کنید.")]
    [InlineData("BAD_REQUEST", ErrorKind.Validation, "درخواست نامعتبر است.")]
    public void Common_errors_have_contract_codes_and_persian_messages(string code, ErrorKind kind, string message)
    {
        Error[] all = [CommonErrors.NotFound, CommonErrors.Unauthorized, CommonErrors.Forbidden, CommonErrors.Conflict,
                       CommonErrors.RateLimited, CommonErrors.Server, CommonErrors.BadRequest];
        var e = all.Single(x => x.Code == code);
        e.Kind.ShouldBe(kind);
        e.Message.ShouldBe(message);
    }
}
```
> نکته: `BAD_REQUEST` را `ErrorKind.Validation` گذاشتیم ولی نگاشت HTTP آن در B-03 بر اساس code به 400 است (نه 422). `ErrorHttpMapping` اول code=`BAD_REQUEST` را چک می‌کند.

`tests/Dokoon.SharedKernel.Tests/EntityTests.cs`
```csharp
namespace Dokoon.SharedKernel.Tests;

public sealed class EntityTests
{
    private sealed record Placed(Guid EventId, DateTimeOffset OccurredAt) : IDomainEvent;
    private sealed class Order : AggregateRoot<Guid>
    {
        public Order(Guid id) { Id = id; }
        public void Place() => Raise(new Placed(Ids.New(), DateTimeOffset.UnixEpoch));
    }
    private sealed class Other : Entity<Guid> { public Other(Guid id) { Id = id; } }

    [Fact]
    public void Same_type_and_id_are_equal()
    {
        var id = Ids.New();
        new Order(id).ShouldBe(new Order(id));
        (new Order(id) == new Order(id)).ShouldBeTrue();
    }

    [Fact]
    public void Different_types_with_same_id_are_not_equal()
    {
        var id = Ids.New();
        new Order(id).Equals(new Other(id)).ShouldBeFalse();
    }

    [Fact]
    public void Aggregate_collects_and_clears_events()
    {
        var o = new Order(Ids.New());
        o.Place();
        o.DomainEvents.Count.ShouldBe(1);
        o.ClearDomainEvents();
        o.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void Ids_are_uuid_v7() => Ids.New().Version.ShouldBe(7);
}
```

`tests/Dokoon.ArchitectureTests/ModuleBoundaryTests.cs`
```csharp
using System.Reflection;
using NetArchTest.Rules;

namespace Dokoon.ArchitectureTests;

public sealed class ModuleBoundaryTests
{
    private static readonly string[] Frameworks = ["Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore", "Npgsql", "StackExchange.Redis"];

    [Fact]
    public void Module_assemblies_are_discovered()
        => ArchitectureScope.ModuleAssemblies().Select(a => a.GetName().Name)
            .ShouldContain("Dokoon.Modules.Sample.Domain");

    [Fact]
    public void SharedKernel_depends_on_nothing_of_ours_or_frameworks()
    {
        var result = Types.InAssembly(typeof(Dokoon.SharedKernel.Error).Assembly).ShouldNot()
            .HaveDependencyOnAny(["Dokoon.BuildingBlocks", "Dokoon.Modules", "Mediator", "FluentValidation", .. Frameworks])
            .GetResult();
        result.IsSuccessful.ShouldBeTrue(string.Join(", ", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void Domain_layers_do_not_depend_on_application_infrastructure_or_frameworks()
    {
        foreach (var asm in ArchitectureScope.ModuleAssemblies().Where(a => a.GetName().Name!.EndsWith(".Domain")))
        {
            var module = ArchitectureScope.ModuleName(asm);
            var result = Types.InAssembly(asm).ShouldNot().HaveDependencyOnAny(
                [$"Dokoon.Modules.{module}.Application", $"Dokoon.Modules.{module}.Infrastructure",
                 $"Dokoon.Modules.{module}.Endpoints", "Dokoon.BuildingBlocks", "Mediator", .. Frameworks]).GetResult();
            result.IsSuccessful.ShouldBeTrue($"{asm.GetName().Name}: {string.Join(", ", result.FailingTypeNames ?? [])}");
        }
    }

    [Fact]
    public void Application_layers_do_not_depend_on_infrastructure_endpoints_or_frameworks()
    {
        foreach (var asm in ArchitectureScope.ModuleAssemblies().Where(a => a.GetName().Name!.EndsWith(".Application")))
        {
            var module = ArchitectureScope.ModuleName(asm);
            var result = Types.InAssembly(asm).ShouldNot().HaveDependencyOnAny(
                [$"Dokoon.Modules.{module}.Infrastructure", $"Dokoon.Modules.{module}.Endpoints",
                 "Dokoon.BuildingBlocks.Infrastructure", "Dokoon.BuildingBlocks.Web", .. Frameworks]).GetResult();
            result.IsSuccessful.ShouldBeTrue($"{asm.GetName().Name}: {string.Join(", ", result.FailingTypeNames ?? [])}");
        }
    }

    [Fact]
    public void Modules_reference_only_contracts_of_other_modules()
    {
        var graph = ArchitectureScope.ModuleAssemblies()
            .Select(a => (a.GetName().Name!, a.GetReferencedAssemblies().Select(r => r.Name!).ToArray()));
        ModuleReferenceRule.Violations(graph).ShouldBeEmpty();
    }

    [Fact]
    public void Reference_rule_detects_a_cross_module_reference()
    {
        var graph = new[]
        {
            ("Dokoon.Modules.Ordering.Application", new[] { "Dokoon.Modules.Catalog.Contracts" }),
            ("Dokoon.Modules.Ordering.Infrastructure", new[] { "Dokoon.Modules.Catalog.Domain" }),
        };
        ModuleReferenceRule.Violations(graph)
            .ShouldBe(["Dokoon.Modules.Ordering.Infrastructure -> Dokoon.Modules.Catalog.Domain"]);
    }
}
```
> `ArchitectureScope` و `ModuleReferenceRule` کد کمکی خود پروژه‌ی تست‌اند و در Step 3 نوشته می‌شوند: `ModuleAssemblies()` همه‌ی `Dokoon.Modules.*.dll` در `AppContext.BaseDirectory` را بار می‌کند؛ پروژه‌ی تست به پنج پروژه‌ی Sample ارجاع دارد. `Violations` رشته‌ی `"<from> -> <to>"` برای هر ارجاع به ماژول دیگر که لایه‌اش `Contracts` نیست برمی‌گرداند.

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test` → Expected: FAIL (تا قبل از ساخت پروژه‌ها: `MSB1003`/نبودن solution؛ بعد از ساخت پروژه‌های خالی: خطای کامپایل `PhoneNumber`/`Money`/... تعریف نشده).

- [ ] **Step 3: Implement**
  - `dotnet new sln --format slnx -n Dokoon`؛ پروژه‌ها و ارجاع‌ها: Application → SharedKernel؛ Infrastructure → Application؛ Web → Application؛ Api → Web + Infrastructure. پکیج‌های B-02: فقط تست (xunit.v3، xunit.runner.visualstudio، Microsoft.NET.Test.Sdk، Shouldly، NSubstitute، NetArchTest.Rules) + `Mediator.Abstractions`/`Mediator.SourceGenerator` و `FluentValidation` برای Application.
  - `PhoneNumber.Create`: طول خام > 32 → شکست؛ ارقام `۰-۹` و `٠-٩` → ASCII؛ حذف فاصله و `-` (فقط این دو، نه هر whitespace)؛ پیشوند `+98`/`0098`/`98` (با طول ۱۲ رقم) → `0`؛ نهایتاً regex `^09\d{9}$`.
  - Template: `templates/dokoon-module/.template.config/template.json` با `shortName: dokoon-module`، `sourceName: ModuleName`؛ پنج پروژه با ارجاع‌های لایه‌ای درست + یک query/validator/handler نمونه + `ModuleNameModule : IModule`. سپس:
    `dotnet new install ./templates/dokoon-module` و `dotnet new dokoon-module -n Sample -o tests/Fixtures/Sample`.
  - `Dokoon.Api/Program.cs`: حداقلی؛ `public partial class Program;` در انتها.

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet build -warnaserror && dotnet test` → Expected: PASS، 0 warning.

- [ ] **Step 5: Commit** — `feat(platform): add solution skeleton, shared kernel and module template (KAN-18)`

---

### Task B-03 (KAN-19): Pipeline اپلیکیشن و نگاشت خطا

**Files:**
- Create: `src/BuildingBlocks/Dokoon.BuildingBlocks.Application/{Behaviors/ValidationBehavior.cs, Behaviors/LoggingBehavior.cs, Behaviors/TransactionBehavior.cs, IUnitOfWork.cs, Paging/*.cs, DependencyInjection.cs}`
- Create: `src/BuildingBlocks/Dokoon.BuildingBlocks.Web/{Errors/ErrorHttpMapping.cs, Errors/ResultHttpExtensions.cs, Errors/DokoonProblemDetails.cs}`
- Modify: `src/Bootstrapper/Dokoon.Api/Program.cs` (ProblemDetails، exception handler، status code pages، گروه `/v1`، بار کردن `IModule`ها از DI)
- Test: `tests/Dokoon.BuildingBlocks.Application.Tests/*.cs`، `tests/Dokoon.BuildingBlocks.Web.Tests/*.cs`، `tests/Dokoon.ArchitectureTests/ValidatorGuardRailTests.cs`، `tests/Dokoon.Api.Tests/{Infrastructure/*.cs, ErrorResponseTests.cs}`

**Interfaces:**
- Consumes: `Result`, `Result<T>`, `IFailureFactory<T>`, `IResultBase`, `CommonErrors`, `IModule` (B-02).
- Produces:
  - `ValidationBehavior<TMessage, TResponse>(IEnumerable<IValidator<TMessage>>) : IPipelineBehavior<TMessage, TResponse> where TMessage : IMessage where TResponse : IFailureFactory<TResponse>` — شکست = `CommonErrors.Validation(fields)` با کلیدهای camelCase.
  - `LoggingBehavior<TMessage, TResponse>(ILogger<LoggingBehavior<TMessage,TResponse>>, TimeProvider)` — فقط نام نوع، مدت و کد خطا؛ هرگز مقدار propertyها.
  - `public interface IUnitOfWork { Task BeginAsync(CancellationToken ct); Task CommitAsync(CancellationToken ct); Task RollbackAsync(CancellationToken ct); }` — هر ماژول با `AddKeyedScoped<IUnitOfWork, …>(moduleName)` ثبت می‌کند.
  - `TransactionBehavior<TMessage, TResponse>(IServiceProvider)` فقط برای `IBaseCommand`؛ نام ماژول از `typeof(TMessage).Namespace` با الگوی `Dokoon.Modules.{Name}.Application…`؛ success → Commit، failure یا exception → Rollback.
  - `services.AddDokoonApplication(params Assembly[] moduleApplicationAssemblies)` — رفتارها را به ترتیب Logging → Validation → Transaction ثبت می‌کند و validatorها را اسکن می‌کند.
  - Paging: `public readonly record struct CursorPosition(DateTimeOffset SortKey, Guid Id)`؛ `public static class CursorCodec { string Encode(CursorPosition p); bool TryDecode(string? cursor, out CursorPosition p); const int MaxLength = 128; }`؛ `public sealed record CursorPage<T>(IReadOnlyList<T> Items, string? NextCursor)`؛ `public sealed record PageRequest(string? Cursor, int Limit = 20)` + `PageRequestValidator` (Limit 1..50، Cursor قابل decode).
  - Web: `public static class ErrorHttpMapping { int StatusCode(Error e); }`؛ `public static IResult ToProblem(this Error e)`؛ `public static IResult ToHttpResult<T>(this Result<T> r, Func<T, IResult> onSuccess)`؛ `DokoonProblemDetails.Configure(ProblemDetailsOptions)` که برای هر ProblemDetails بدون `code`، بر اساس status کد و پیام جدول را می‌گذارد و `traceId` اضافه می‌کند.
  - Api.Tests infra: `DokoonApiFactory`، `TestSettings.Valid`، `TestModule`، `CollectingSink` (پایین) — تسک‌های B-05..B-08 از همین‌ها استفاده می‌کنند و فقط endpoint به `TestModule` اضافه می‌کنند.

- [ ] **Step 1: Write the failing tests**

`tests/Dokoon.BuildingBlocks.Application.Tests/ValidationBehaviorTests.cs`
```csharp
using Dokoon.BuildingBlocks.Application.Behaviors;
using FluentValidation;
using Mediator;

namespace Dokoon.BuildingBlocks.Application.Tests;

public sealed record PingCommand(string Name) : ICommand<Result<string>>;

public sealed class PingValidator : AbstractValidator<PingCommand>
{
    public PingValidator() => RuleFor(x => x.Name).NotEmpty().MaximumLength(5);
}

public sealed class ValidationBehaviorTests
{
    private static ValueTask<Result<string>> Next(PingCommand _, CancellationToken __) => ValueTask.FromResult(Result<string>.Success("ok"));

    [Fact]
    public async Task Invalid_request_short_circuits_with_validation_error()
    {
        var behavior = new ValidationBehavior<PingCommand, Result<string>>([new PingValidator()]);
        var called = false;

        var result = await behavior.Handle(new PingCommand(""), (m, ct) => { called = true; return Next(m, ct); }, TestContext.Current.CancellationToken);

        called.ShouldBeFalse();
        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("VALIDATION_FAILED");
        var fields = result.Error.Details!["fields"].ShouldBeAssignableTo<IReadOnlyDictionary<string, string[]>>()!;
        fields.Keys.ShouldBe(["name"]);
    }

    [Fact]
    public async Task Valid_request_calls_next()
    {
        var behavior = new ValidationBehavior<PingCommand, Result<string>>([new PingValidator()]);
        var result = await behavior.Handle(new PingCommand("ali"), Next, TestContext.Current.CancellationToken);
        result.Value.ShouldBe("ok");
    }

    [Fact]
    public async Task All_failures_from_all_validators_are_reported()
    {
        var second = new InlineValidator<PingCommand>();
        second.RuleFor(x => x.Name).Must(n => n != "toolong").WithMessage("blocked");
        var behavior = new ValidationBehavior<PingCommand, Result<string>>([new PingValidator(), second]);

        var result = await behavior.Handle(new PingCommand("toolong"), Next, TestContext.Current.CancellationToken);

        var fields = (IReadOnlyDictionary<string, string[]>)result.Error.Details!["fields"]!;
        fields["name"].Length.ShouldBe(2);
    }
}
```
> اگر امضای `MessageHandlerDelegate` در نسخه‌ی نصب‌شده‌ی Mediator متفاوت بود، فقط lambdaهای `Next` را با امضای واقعی تطبیق بده؛ assertionها ثابت می‌مانند.

`tests/Dokoon.BuildingBlocks.Application.Tests/LoggingBehaviorTests.cs`
```csharp
using Dokoon.BuildingBlocks.Application.Behaviors;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.BuildingBlocks.Application.Tests;

public sealed class LoggingBehaviorTests
{
    [Fact]
    public async Task Logs_request_type_but_never_property_values()
    {
        var logger = new FakeLogger<LoggingBehavior<PingCommand, Result<string>>>();
        var behavior = new LoggingBehavior<PingCommand, Result<string>>(logger, new FakeTimeProvider());

        await behavior.Handle(new PingCommand("secret-value"), (_, _) => ValueTask.FromResult<Result<string>>(new Error("X_FAILED", "x", ErrorKind.Conflict)), TestContext.Current.CancellationToken);

        var records = logger.Collector.GetSnapshot();
        records.ShouldContain(r => r.Message.Contains("PingCommand"));
        records.ShouldContain(r => r.Level == LogLevel.Warning && r.Message.Contains("X_FAILED"));
        records.ShouldNotContain(r => r.Message.Contains("secret-value"));
        records.SelectMany(r => r.StructuredState ?? []).ShouldNotContain(kv => kv.Value == "secret-value");
    }
}
```

`tests/Dokoon.BuildingBlocks.Application.Tests/TransactionBehaviorTests.cs`
```csharp
using Dokoon.BuildingBlocks.Application;
using Dokoon.BuildingBlocks.Application.Behaviors;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Dokoon.Modules.Sample.Application.TxFixtures
{
    public sealed record DoThing : ICommand<Result>;
    public sealed record ReadThing : IQuery<Result>;
}

namespace Dokoon.BuildingBlocks.Application.Tests
{
    using Dokoon.Modules.Sample.Application.TxFixtures;

    public sealed class TransactionBehaviorTests
    {
        private readonly IUnitOfWork _uow = Substitute.For<IUnitOfWork>();
        private IServiceProvider Provider() => new ServiceCollection().AddKeyedSingleton("Sample", _uow).BuildServiceProvider();
        private static CancellationToken Ct => TestContext.Current.CancellationToken;

        [Fact]
        public async Task Successful_command_commits()
        {
            var b = new TransactionBehavior<DoThing, Result>(Provider());
            await b.Handle(new DoThing(), (_, _) => ValueTask.FromResult(Result.Success()), Ct);
            Received.InOrder(() => { _uow.BeginAsync(Arg.Any<CancellationToken>()); _uow.CommitAsync(Arg.Any<CancellationToken>()); });
            await _uow.DidNotReceive().RollbackAsync(Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task Failed_result_rolls_back()
        {
            var b = new TransactionBehavior<DoThing, Result>(Provider());
            await b.Handle(new DoThing(), (_, _) => ValueTask.FromResult(Result.Failure(CommonErrors.Conflict)), Ct);
            await _uow.Received(1).RollbackAsync(Arg.Any<CancellationToken>());
            await _uow.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task Exception_rolls_back_and_rethrows()
        {
            var b = new TransactionBehavior<DoThing, Result>(Provider());
            await Should.ThrowAsync<InvalidOperationException>(async () =>
                await b.Handle(new DoThing(), (_, _) => throw new InvalidOperationException(), Ct));
            await _uow.Received(1).RollbackAsync(Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task Queries_are_not_wrapped()
        {
            var b = new TransactionBehavior<ReadThing, Result>(Provider());
            await b.Handle(new ReadThing(), (_, _) => ValueTask.FromResult(Result.Success()), Ct);
            await _uow.DidNotReceive().BeginAsync(Arg.Any<CancellationToken>());
        }
    }
}
```

`tests/Dokoon.BuildingBlocks.Application.Tests/CursorTests.cs`
```csharp
using Dokoon.BuildingBlocks.Application.Paging;

namespace Dokoon.BuildingBlocks.Application.Tests;

public sealed class CursorTests
{
    [Fact]
    public void Round_trips()
    {
        var p = new CursorPosition(new DateTimeOffset(2026, 11, 28, 6, 30, 0, TimeSpan.Zero), Ids.New());
        var encoded = CursorCodec.Encode(p);

        encoded.Length.ShouldBeLessThanOrEqualTo(CursorCodec.MaxLength);
        encoded.ShouldMatch("^[A-Za-z0-9_-]+$");
        CursorCodec.TryDecode(encoded, out var back).ShouldBeTrue();
        back.ShouldBe(p);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("!!!")]
    [InlineData("AAAA")]
    public void Malformed_cursor_is_rejected(string? cursor)
        => CursorCodec.TryDecode(cursor, out _).ShouldBeFalse();

    [Fact]
    public void Oversized_cursor_is_rejected_before_decoding()
        => CursorCodec.TryDecode(new string('A', CursorCodec.MaxLength + 1), out _).ShouldBeFalse();

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(50, true)]
    [InlineData(51, false)]
    public void Page_limit_is_bounded(int limit, bool valid)
        => new PageRequestValidator().Validate(new PageRequest(null, limit)).IsValid.ShouldBe(valid);

    [Fact]
    public void Undecodable_cursor_fails_validation()
        => new PageRequestValidator().Validate(new PageRequest("!!!", 20)).IsValid.ShouldBeFalse();
}
```

`tests/Dokoon.BuildingBlocks.Web.Tests/ErrorMappingTests.cs`
```csharp
using System.Text.Json;
using Dokoon.BuildingBlocks.Web.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.BuildingBlocks.Web.Tests;

public sealed class ErrorMappingTests
{
    [Theory]
    [InlineData(ErrorKind.Validation, 422)]
    [InlineData(ErrorKind.NotFound, 404)]
    [InlineData(ErrorKind.Conflict, 409)]
    [InlineData(ErrorKind.Unauthorized, 401)]
    [InlineData(ErrorKind.Forbidden, 403)]
    [InlineData(ErrorKind.RateLimited, 429)]
    [InlineData(ErrorKind.Unexpected, 500)]
    public void Kind_maps_to_status(ErrorKind kind, int status)
        => ErrorHttpMapping.StatusCode(new Error("ANY", "x", kind)).ShouldBe(status);

    [Fact]
    public void Bad_request_code_maps_to_400() => ErrorHttpMapping.StatusCode(CommonErrors.BadRequest).ShouldBe(400);

    [Fact]
    public async Task Problem_body_has_contract_shape()
    {
        var error = new Error("OUT_OF_ZONE", "خارج از محدوده", ErrorKind.Validation) { Details = new Dictionary<string, object?> { ["cityId"] = "c1" } };
        var (status, contentType, json) = await Execute(error.ToProblem());

        status.ShouldBe(422);
        contentType.ShouldStartWith("application/problem+json");
        json.GetProperty("code").GetString().ShouldBe("OUT_OF_ZONE");
        json.GetProperty("message").GetString().ShouldBe("خارج از محدوده");
        json.GetProperty("details").GetProperty("cityId").GetString().ShouldBe("c1");
    }

    [Fact]
    public async Task Success_result_uses_success_projection()
    {
        Result<int> r = 7;
        var (status, _, json) = await Execute(r.ToHttpResult(v => Results.Ok(new { v })));
        status.ShouldBe(200);
        json.GetProperty("v").GetInt32().ShouldBe(7);
    }

    private static async Task<(int, string, JsonElement)> Execute(IResult result)
    {
        var ctx = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddLogging().AddProblemDetails().BuildServiceProvider(),
            Response = { Body = new MemoryStream() },
        };
        await result.ExecuteAsync(ctx);
        ctx.Response.Body.Position = 0;
        using var doc = await JsonDocument.ParseAsync(ctx.Response.Body);
        return (ctx.Response.StatusCode, ctx.Response.ContentType ?? "", doc.RootElement.Clone());
    }
}
```

`tests/Dokoon.ArchitectureTests/ValidatorGuardRailTests.cs`
```csharp
using FluentValidation;
using Mediator;

namespace Dokoon.ArchitectureTests;

public sealed record UnvalidatedFixtureCommand(string Value) : ICommand<Dokoon.SharedKernel.Result>;
public sealed record ParameterlessFixtureQuery : IQuery<Dokoon.SharedKernel.Result>;

public sealed class ValidatorGuardRailTests
{
    [Fact]
    public void Every_module_request_with_input_has_a_validator()
    {
        var missing = ArchitectureScope.ModuleAssemblies()
            .Where(a => a.GetName().Name!.EndsWith(".Application"))
            .SelectMany(ValidatorGuardRail.MissingValidators);
        missing.ShouldBeEmpty();
    }

    [Fact]
    public void Guard_rail_reports_a_request_without_validator_and_ignores_parameterless_ones()
    {
        var missing = ValidatorGuardRail.MissingValidators(typeof(ValidatorGuardRailTests).Assembly).ToArray();
        missing.ShouldContain(nameof(UnvalidatedFixtureCommand));
        missing.ShouldNotContain(nameof(ParameterlessFixtureQuery));
    }
}
```
> `ValidatorGuardRail.MissingValidators(Assembly)` (کد کمکی پروژه‌ی تست): نام هر نوع غیرانتزاعی که `Mediator.IMessage` را پیاده می‌کند، حداقل یک property عمومی instance دارد و در همان assembly هیچ `IValidator<T>`ی برایش نیست.

`tests/Dokoon.Api.Tests/Infrastructure/DokoonApiFactory.cs` (زیرساخت مشترک تست‌های HTTP)
```csharp
using Dokoon.BuildingBlocks.Web;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Core;

namespace Dokoon.Api.Tests.Infrastructure;

public sealed class DokoonApiFactory(string environment, IDictionary<string, string?>? overrides = null)
    : WebApplicationFactory<Program>
{
    public DokoonApiFactory() : this("Development") { } // xUnit class fixtures need a parameterless constructor

    public CollectingSink Logs { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        var settings = new Dictionary<string, string?>(TestSettings.Valid);
        foreach (var (k, v) in overrides ?? new Dictionary<string, string?>()) settings[k] = v;
        foreach (var (k, v) in settings) builder.UseSetting(k, v);

        builder.ConfigureTestServices(s =>
        {
            s.AddSingleton<IModule, TestModule>();
            s.AddSingleton<ILogEventSink>(Logs);
            s.AddSingleton<IStartupFilter, TestRemoteIpStartupFilter>();
        });
    }

    public HttpClient Https(bool redirects = false)
        => CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = redirects });

    public HttpClient Http()
        => CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("http://localhost"), AllowAutoRedirect = false });
}

public static class TestSettings
{
    // Obviously synthetic values. No connection is opened at startup.
    public static readonly IReadOnlyDictionary<string, string?> Valid = new Dictionary<string, string?>
    {
        ["Database:ConnectionString"] = "Host=localhost;Database=dokoon_test;Username=test;Password=test",
        ["Redis:ConnectionString"] = "localhost:6379,abortConnect=false",
        ["Storage:Endpoint"] = "http://localhost:9000",
        ["Storage:AccessKey"] = "test-access",
        ["Storage:SecretKey"] = "test-secret",
        ["Storage:Bucket"] = "dokoon-test",
        ["HttpsRedirection:HttpsPort"] = "443",
        ["RateLimiting:Budgets:General"] = "1000",
        ["RateLimiting:Budgets:Otp"] = "1000",
    };
}
```

`tests/Dokoon.Api.Tests/Infrastructure/TestModule.cs`
```csharp
using Dokoon.BuildingBlocks.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.Tests.Infrastructure;

/// <summary>Test-only endpoints, mounted under /v1/__test through the same IModule path as real modules.</summary>
internal sealed class TestModule : IModule
{
    public string Name => "Test";
    public void AddServices(IServiceCollection services, IConfiguration configuration) { }

    public void MapEndpoints(IEndpointRouteBuilder v1)
    {
        var g = v1.MapGroup("/__test");
        g.MapGet("/ok", () => Results.Ok(new { ok = true })).AllowAnonymous();
        g.MapGet("/throw", IResult () => throw new InvalidOperationException("boom-internal-detail")).AllowAnonymous();
        g.MapPost("/echo", (EchoBody body) => Results.Ok(body)).AllowAnonymous();
        g.MapGet("/protected", () => Results.Ok()); // no AllowAnonymous: deny-by-default must apply
        // B-06 / B-08 add endpoints here.
    }
}

public sealed record EchoBody(string Name);
```

`tests/Dokoon.Api.Tests/Infrastructure/CollectingSink.cs` و `TestRemoteIpStartupFilter.cs`
```csharp
using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Serilog.Core;
using Serilog.Events;

namespace Dokoon.Api.Tests.Infrastructure;

public sealed class CollectingSink : ILogEventSink
{
    public ConcurrentQueue<LogEvent> Events { get; } = new();
    public void Emit(LogEvent logEvent) => Events.Enqueue(logEvent);
    public IEnumerable<string> Rendered => Events.Select(e => e.RenderMessage());
}

/// <summary>Lets a test choose the TCP peer address via X-Test-Remote-IP (outermost middleware, test-only).</summary>
internal sealed class TestRemoteIpStartupFilter : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use((ctx, n) =>
        {
            if (ctx.Request.Headers.TryGetValue("X-Test-Remote-IP", out var ip)) ctx.Connection.RemoteIpAddress = IPAddress.Parse(ip!);
            return n(ctx);
        });
        next(app);
    };
}
```

`tests/Dokoon.Api.Tests/ErrorResponseTests.cs`
```csharp
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Dokoon.Api.Tests.Infrastructure;

namespace Dokoon.Api.Tests;

public sealed class ErrorResponseTests : IClassFixture<DokoonApiFactory>
{
    private readonly HttpClient _client;
    public ErrorResponseTests(DokoonApiFactory f) => _client = f.Https();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Test_module_endpoints_are_mounted_under_v1()
        => (await _client.GetAsync("/v1/__test/ok", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

    [Fact]
    public async Task Unknown_route_returns_not_found_problem()
    {
        var res = await _client.GetAsync("/v1/does-not-exist", Ct);
        res.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var body = await res.Content.ReadFromJsonAsync<JsonElement>(Ct);
        body.GetProperty("code").GetString().ShouldBe("NOT_FOUND");
        body.GetProperty("message").GetString().ShouldBe("موردی پیدا نشد.");
        body.TryGetProperty("traceId", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task Unhandled_exception_returns_server_error_without_internals()
    {
        var res = await _client.GetAsync("/v1/__test/throw", Ct);
        res.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        var text = await res.Content.ReadAsStringAsync(Ct);
        text.ShouldNotContain("boom-internal-detail");
        text.ShouldNotContain("InvalidOperationException");
        text.ShouldNotContain(" at ");
        JsonDocument.Parse(text).RootElement.GetProperty("code").GetString().ShouldBe("SERVER_ERROR");
    }

    [Fact]
    public async Task Malformed_json_returns_bad_request_problem()
    {
        var res = await _client.PostAsync("/v1/__test/echo", new StringContent("{\"name\":", Encoding.UTF8, "application/json"), Ct);
        res.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var text = await res.Content.ReadAsStringAsync(Ct);
        text.ShouldNotContain("System.");
        JsonDocument.Parse(text).RootElement.GetProperty("code").GetString().ShouldBe("BAD_REQUEST");
    }

    [Fact]
    public async Task Wrong_content_type_is_not_a_server_error()
    {
        var res = await _client.PostAsync("/v1/__test/echo", new StringContent("name=x", Encoding.UTF8, "application/x-www-form-urlencoded"), Ct);
        ((int)res.StatusCode).ShouldBeInRange(400, 499);
        (await res.Content.ReadFromJsonAsync<JsonElement>(Ct)).TryGetProperty("code", out _).ShouldBeTrue();
    }
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test` → Expected: FAIL (کامپایل: `ValidationBehavior`، `CursorCodec`، `ErrorHttpMapping`، `ValidatorGuardRail` تعریف نشده؛ بعد از کامپایل، تست‌های Api با 404 بدون `code`).

- [ ] **Step 3: Implement** (طبق Interfaces)
  - Program: `AddProblemDetails(DokoonProblemDetails.Configure)`، `UseExceptionHandler()` (بدون developer exception page حتی در Development برای مسیرهای `/v1`)، `UseStatusCodePages()`، `var v1 = app.MapGroup("/v1")`، `foreach (var m in app.Services.GetServices<IModule>()) m.MapEndpoints(v1);`، و لیست ایستای ماژول‌های واقعی (فعلاً خالی) که قبل از Build روی آن‌ها `AddServices` و ثبت `IModule` انجام می‌شود.
  - احراز هویت placeholder: `AddAuthentication(OpaqueTokenDefaults.Scheme)` با handlerی که همیشه `NoResult` می‌دهد و challenge را به ProblemDetails `UNAUTHORIZED` تبدیل می‌کند (E1 آن را پر می‌کند)؛ `AddAuthorization(o => o.FallbackPolicy = authenticated)`.
  - `CursorCodec`: ۸ بایت ticks UTC + ۱۶ بایت Guid → base64url (۳۲ کاراکتر)؛ هر طول دیگری بعد از decode = false.

- [ ] **Step 4: Run tests to verify they pass** — `dotnet test` → PASS.

- [ ] **Step 5: Commit** — `feat(platform): add mediator pipeline, cursor paging and contract error mapping (KAN-19)`

---

### Task B-04 (KAN-20): زیرساخت داده (EF Core، Outbox/Inbox، Idempotency، roleها)

**Files:**
- Create: `src/BuildingBlocks/Dokoon.BuildingBlocks.Infrastructure/Persistence/{ModuleDbContext.cs, DbContextOptionsExtensions.cs, Conventions/*.cs}`، `Outbox/{OutboxMessage.cs, OutboxInterceptor.cs, OutboxProcessor.cs, IOutboxPublisher.cs}`، `Inbox/{InboxMessage.cs, InboxGuard.cs}`، `Idempotency/{PlatformDbContext.cs, IdempotencyStore.cs, IdempotencyBegin.cs}`، `Persistence/EfUnitOfWork.cs`، مهاجرت اولیه‌ی `PlatformDbContext`
- Create: `deploy/db/init/01-roles.sh`، `deploy/db/init/sql/roles.sql`
- Test: `tests/Dokoon.BuildingBlocks.Infrastructure.IntegrationTests/*.cs`

**Interfaces:**
- Consumes: `AggregateRoot<TId>`, `IHasDomainEvents`, `IDomainEvent`, `IUnitOfWork` (B-02/B-03).
- Produces:
  - `public abstract class ModuleDbContext(DbContextOptions options, string schema) : DbContext(options)` — `HasDefaultSchema(schema)`، جدول‌های `outbox_messages` و `inbox_messages` در همان schema، اعمال configurationهای assembly کلاس مشتق، و قرارداد زمان: هر `DateTimeOffset` با converter به UTC؛ هر property از نوع `DateTime`/`DateTime?` هنگام ساخت مدل `InvalidOperationException` با پیامی شامل نام entity.property و کلمه‌ی `DateTime`.
  - `public static DbContextOptionsBuilder UseDokoonPostgres(this DbContextOptionsBuilder b, string connectionString, string schema, Assembly migrationsAssembly)` — Npgsql + NetTopologySuite + snake_case + جدول تاریخچه `__ef_migrations_history` در همان schema + `OutboxInterceptor`.
  - `OutboxMessage(Guid Id, string Type, string Payload /* jsonb */, DateTimeOffset OccurredAt, DateTimeOffset? ProcessedAt, int Attempts, string? Error)`؛ `OutboxInterceptor(TimeProvider)` رویدادهای `IHasDomainEvents` را در همان SaveChanges به ردیف تبدیل و پاک می‌کند؛ `Type` = `AssemblyQualifiedName` بدون version.
  - `public interface IOutboxPublisher { Task PublishAsync(IDomainEvent domainEvent, CancellationToken ct); }`
  - `public sealed class OutboxProcessor<TContext>(TContext db, IOutboxPublisher publisher, TimeProvider clock) where TContext : ModuleDbContext` با `Task<int> ProcessBatchAsync(int batchSize, CancellationToken ct)` — انتخاب با `FOR UPDATE SKIP LOCKED`، ترتیب `occurred_at`، فقط `processed_at IS NULL AND attempts < OutboxProcessor.MaxAttempts (=5)`؛ خطا → `attempts+1`، `error` حداکثر ۲۰۰۰ کاراکتر.
  - `public sealed class InboxGuard<TContext>(TContext db) { Task<bool> TryMarkProcessedAsync(Guid messageId, string consumer, CancellationToken ct); }` — کلید اصلی `(message_id, consumer)`.
  - `PlatformDbContext` (schema `platform`) + `IdempotencyStore(PlatformDbContext, TimeProvider)`:
    `Task<IdempotencyBegin> BeginAsync(string scope, string key, string requestHash, CancellationToken ct)` و `Task CompleteAsync(string scope, string key, int statusCode, string responseBody, CancellationToken ct)`؛
    `public abstract record IdempotencyBegin { sealed record Started; sealed record Replay(int StatusCode, string Body); sealed record InProgress; sealed record Mismatch; }`؛ عمر کلید ۲۴ ساعت (`IdempotencyStore.Lifetime`).
  - `EfUnitOfWork<TContext> : IUnitOfWork` (Begin = `Database.BeginTransactionAsync`، Commit = SaveChanges + commit).
  - roleها: `dokoon_owner` (مالک DB و schemaها، اجرای migration) و `dokoon_app` (فقط `SELECT, INSERT, UPDATE, DELETE` روی جدول‌ها و `USAGE, SELECT` روی sequenceها از طریق `ALTER DEFAULT PRIVILEGES FOR ROLE dokoon_owner`، و `USAGE` روی schemaهای آینده)؛ `CREATE` روی schema `public` از `PUBLIC` گرفته می‌شود؛ `CREATE EXTENSION IF NOT EXISTS postgis`. اسکریپت SQL با متغیرهای psql `:'owner_password'` و `:'app_password'` و `:"dbname"`.

- [ ] **Step 1: Write the failing tests**

`tests/Dokoon.BuildingBlocks.Infrastructure.IntegrationTests/PostgresFixture.cs`
```csharp
using Npgsql;
using Testcontainers.PostgreSql;

namespace Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;

public sealed class PostgresFixture : IAsyncLifetime
{
    public const string OwnerPassword = "test_owner_pw";
    public const string AppPassword = "test_app_pw";
    private readonly PostgreSqlContainer _pg = new PostgreSqlBuilder().WithImage("postgis/postgis:17-3.5").WithDatabase("dokoon").Build();

    public string Owner => Conn("dokoon_owner", OwnerPassword);
    public string App => Conn("dokoon_app", AppPassword);

    public async ValueTask InitializeAsync()
    {
        await _pg.StartAsync();
        var sql = await File.ReadAllBytesAsync(Path.Combine(RepoRoot(), "deploy/db/init/sql/roles.sql"));
        await _pg.CopyAsync(sql, "/tmp/roles.sql");
        var r = await _pg.ExecAsync(["psql", "-v", "ON_ERROR_STOP=1", "-U", "postgres", "-d", "dokoon",
            "-v", $"owner_password={OwnerPassword}", "-v", $"app_password={AppPassword}", "-v", "dbname=dokoon", "-f", "/tmp/roles.sql"]);
        if (r.ExitCode != 0) throw new InvalidOperationException(r.Stderr);
    }

    public ValueTask DisposeAsync() => _pg.DisposeAsync();

    private string Conn(string user, string pw) => new NpgsqlConnectionStringBuilder(_pg.GetConnectionString()) { Username = user, Password = pw }.ConnectionString;

    public static string RepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "Dokoon.slnx"))) d = d.Parent;
        return d?.FullName ?? throw new DirectoryNotFoundException("Dokoon.slnx not found");
    }
}

[CollectionDefinition(nameof(PostgresCollection))]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>;
```

`tests/Dokoon.BuildingBlocks.Infrastructure.IntegrationTests/TestModel.cs`
```csharp
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;

public sealed record TestOrderPlaced(Guid EventId, DateTimeOffset OccurredAt, Guid OrderId, string CustomerName) : IDomainEvent;

public sealed class TestOrder : AggregateRoot<Guid>
{
    private TestOrder() { }
    public TestOrder(Guid id, string customerName, DateTimeOffset placedAt, Point location)
    { Id = id; CustomerName = customerName; PlacedAt = placedAt; Location = location; }
    public string CustomerName { get; private set; } = "";
    public DateTimeOffset PlacedAt { get; private set; }
    public Point Location { get; private set; } = null!;
    public void Place() => Raise(new TestOrderPlaced(Ids.New(), PlacedAt, Id, CustomerName));
}

public sealed class TestDbContext(DbContextOptions<TestDbContext> o) : ModuleDbContext(o, "testmod")
{
    public DbSet<TestOrder> Orders => Set<TestOrder>();
    public static TestDbContext Create(string cs)
        => new(new DbContextOptionsBuilder<TestDbContext>().UseDokoonPostgres(cs, "testmod", typeof(TestDbContext).Assembly).Options);
}

public sealed class BadEntity { public Guid Id { get; set; } public DateTime CreatedAt { get; set; } }
public sealed class BadDbContext(DbContextOptions<BadDbContext> o) : ModuleDbContext(o, "bad")
{
    public DbSet<BadEntity> Items => Set<BadEntity>();
}
```

`tests/Dokoon.BuildingBlocks.Infrastructure.IntegrationTests/RoleTests.cs`
```csharp
using Npgsql;

namespace Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;

[Collection(nameof(PostgresCollection))]
public sealed class RoleTests(PostgresFixture db)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task Exec(string cs, string sql)
    {
        await using var c = new NpgsqlConnection(cs);
        await c.OpenAsync(Ct);
        await using var cmd = new NpgsqlCommand(sql, c);
        await cmd.ExecuteNonQueryAsync(Ct);
    }

    [Fact]
    public async Task App_role_has_dml_but_no_ddl()
    {
        await Exec(db.Owner, "CREATE SCHEMA IF NOT EXISTS roletest; CREATE TABLE IF NOT EXISTS roletest.t (id int primary key);");

        await Exec(db.App, "INSERT INTO roletest.t VALUES (1); UPDATE roletest.t SET id = 2; SELECT * FROM roletest.t; DELETE FROM roletest.t;");

        (await Should.ThrowAsync<PostgresException>(() => Exec(db.App, "CREATE TABLE roletest.x (id int)"))).SqlState.ShouldBe("42501");
        (await Should.ThrowAsync<PostgresException>(() => Exec(db.App, "TRUNCATE roletest.t"))).SqlState.ShouldBe("42501");
        (await Should.ThrowAsync<PostgresException>(() => Exec(db.App, "DROP TABLE roletest.t"))).SqlState.ShouldBe("42501");
        (await Should.ThrowAsync<PostgresException>(() => Exec(db.App, "CREATE SCHEMA evil"))).SqlState.ShouldBe("42501");
        (await Should.ThrowAsync<PostgresException>(() => Exec(db.App, "CREATE TABLE public.x (id int)"))).SqlState.ShouldBe("42501");
    }

    [Fact]
    public async Task Postgis_is_available() => await Exec(db.App, "SELECT PostGIS_Version()");
}
```

`tests/Dokoon.BuildingBlocks.Infrastructure.IntegrationTests/ConventionTests.cs`
```csharp
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using NetTopologySuite.Geometries;
using Npgsql;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure.Internal;

namespace Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;

[Collection(nameof(PostgresCollection))]
public sealed class ConventionTests(PostgresFixture db) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await using var owner = TestDbContext.Create(db.Owner);
        await owner.Database.EnsureCreatedAsync(Ct); // test-only; production uses migration bundles
    }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Names_are_snake_case_in_module_schema_with_timestamptz_and_geometry()
    {
        await using var c = new NpgsqlConnection(db.Owner);
        await c.OpenAsync(Ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT column_name, data_type, udt_name FROM information_schema.columns WHERE table_schema='testmod' AND table_name='test_orders'", c);
        var cols = new Dictionary<string, (string Type, string Udt)>();
        await using (var r = await cmd.ExecuteReaderAsync(Ct))
            while (await r.ReadAsync(Ct)) cols[r.GetString(0)] = (r.GetString(1), r.GetString(2));

        cols.Keys.ShouldBe(["id", "customer_name", "placed_at", "location"], ignoreOrder: true);
        cols["placed_at"].Type.ShouldBe("timestamp with time zone");
        cols["location"].Udt.ShouldBe("geometry");
        cols["id"].Udt.ShouldBe("uuid");
    }

    [Fact]
    public void Migrations_history_lives_in_module_schema()
    {
        using var ctx = TestDbContext.Create(db.App);
        var ext = ctx.GetService<IDbContextOptions>().FindExtension<NpgsqlOptionsExtension>()!;
        ext.MigrationsHistoryTableSchema.ShouldBe("testmod");
        ext.MigrationsHistoryTableName.ShouldBe("__ef_migrations_history");
    }

    [Fact]
    public async Task DateTimeOffset_is_stored_and_read_as_utc()
    {
        var id = Ids.New();
        await using (var ctx = TestDbContext.Create(db.App))
        {
            ctx.Orders.Add(new TestOrder(id, "x", new DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.FromHours(3.5)), new Point(51.4, 35.7) { SRID = 4326 }));
            await ctx.SaveChangesAsync(Ct);
        }
        await using var read = TestDbContext.Create(db.App);
        var o = await read.Orders.SingleAsync(x => x.Id == id, Ct);
        o.PlacedAt.Offset.ShouldBe(TimeSpan.Zero);
        o.PlacedAt.UtcDateTime.ShouldBe(new DateTime(2026, 11, 28, 6, 30, 0, DateTimeKind.Utc));
    }

    [Fact]
    public void DateTime_properties_are_forbidden()
    {
        using var ctx = new BadDbContext(new DbContextOptionsBuilder<BadDbContext>()
            .UseDokoonPostgres(db.App, "bad", typeof(BadDbContext).Assembly).Options);
        var ex = Should.Throw<InvalidOperationException>(() => _ = ctx.Model);
        ex.Message.ShouldContain("BadEntity.CreatedAt");
        ex.Message.ShouldContain("DateTime");
    }
}
```

`tests/Dokoon.BuildingBlocks.Infrastructure.IntegrationTests/OutboxInboxTests.cs`
```csharp
using Dokoon.BuildingBlocks.Infrastructure.Inbox;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using NetTopologySuite.Geometries;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;

[Collection(nameof(PostgresCollection))]
public sealed class OutboxInboxTests(PostgresFixture db) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await using var owner = TestDbContext.Create(db.Owner);
        await owner.Database.EnsureCreatedAsync(Ct);
        await owner.Database.ExecuteSqlRawAsync("DELETE FROM testmod.outbox_messages; DELETE FROM testmod.inbox_messages;", Ct);
    }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static TestOrder NewOrder(string name = "Sara")
    {
        var o = new TestOrder(Ids.New(), name, DateTimeOffset.UtcNow, new Point(51.4, 35.7) { SRID = 4326 });
        o.Place();
        return o;
    }

    [Fact]
    public async Task Domain_events_become_outbox_rows_in_the_same_save()
    {
        await using var ctx = TestDbContext.Create(db.App);
        var order = NewOrder();
        ctx.Orders.Add(order);
        await ctx.SaveChangesAsync(Ct);

        order.DomainEvents.ShouldBeEmpty();
        var row = await ctx.Set<OutboxMessage>().SingleAsync(Ct);
        row.Type.ShouldContain(nameof(TestOrderPlaced));
        row.Payload.ShouldContain("Sara");
        row.ProcessedAt.ShouldBeNull();
    }

    [Fact]
    public async Task Rolled_back_transaction_leaves_no_outbox_row()
    {
        await using (var ctx = TestDbContext.Create(db.App))
        {
            await using var tx = await ctx.Database.BeginTransactionAsync(Ct);
            ctx.Orders.Add(NewOrder());
            await ctx.SaveChangesAsync(Ct);
            await tx.RollbackAsync(Ct);
        }
        await using var check = TestDbContext.Create(db.App);
        (await check.Set<OutboxMessage>().CountAsync(Ct)).ShouldBe(0);
    }

    [Fact]
    public async Task Processor_publishes_and_marks_processed()
    {
        await using (var ctx = TestDbContext.Create(db.App)) { ctx.Orders.Add(NewOrder()); await ctx.SaveChangesAsync(Ct); }
        var publisher = Substitute.For<IOutboxPublisher>();

        await using var db2 = TestDbContext.Create(db.App);
        (await new OutboxProcessor<TestDbContext>(db2, publisher, new FakeTimeProvider()).ProcessBatchAsync(10, Ct)).ShouldBe(1);

        await publisher.Received(1).PublishAsync(Arg.Is<IDomainEvent>(e => e is TestOrderPlaced), Arg.Any<CancellationToken>());
        (await db2.Set<OutboxMessage>().AsNoTracking().SingleAsync(Ct)).ProcessedAt.ShouldNotBeNull();
    }

    [Fact]
    public async Task Failed_publish_records_attempt_and_error()
    {
        await using (var ctx = TestDbContext.Create(db.App)) { ctx.Orders.Add(NewOrder()); await ctx.SaveChangesAsync(Ct); }
        var publisher = Substitute.For<IOutboxPublisher>();
        publisher.PublishAsync(default!, default).ThrowsAsyncForAnyArgs(new InvalidOperationException(new string('x', 5000)));

        await using var db2 = TestDbContext.Create(db.App);
        await new OutboxProcessor<TestDbContext>(db2, publisher, new FakeTimeProvider()).ProcessBatchAsync(10, Ct);

        var row = await db2.Set<OutboxMessage>().AsNoTracking().SingleAsync(Ct);
        row.ProcessedAt.ShouldBeNull();
        row.Attempts.ShouldBe(1);
        row.Error!.Length.ShouldBeLessThanOrEqualTo(2000);
    }

    [Fact]
    public async Task Poison_message_stops_after_max_attempts()
    {
        await using (var ctx = TestDbContext.Create(db.App)) { ctx.Orders.Add(NewOrder()); await ctx.SaveChangesAsync(Ct); }
        var publisher = Substitute.For<IOutboxPublisher>();
        publisher.PublishAsync(default!, default).ThrowsAsyncForAnyArgs(new InvalidOperationException("always"));

        for (var i = 0; i < OutboxProcessor.MaxAttempts + 3; i++)
        {
            await using var d = TestDbContext.Create(db.App);
            await new OutboxProcessor<TestDbContext>(d, publisher, new FakeTimeProvider()).ProcessBatchAsync(10, Ct);
        }

        await publisher.ReceivedWithAnyArgs(OutboxProcessor.MaxAttempts).PublishAsync(default!, default);
    }

    [Fact]
    public async Task Inbox_accepts_a_message_once_per_consumer()
    {
        await using var ctx = TestDbContext.Create(db.App);
        var guard = new InboxGuard<TestDbContext>(ctx);
        var id = Ids.New();

        (await guard.TryMarkProcessedAsync(id, "ordering.notify", Ct)).ShouldBeTrue();
        (await guard.TryMarkProcessedAsync(id, "ordering.notify", Ct)).ShouldBeFalse();
        (await guard.TryMarkProcessedAsync(id, "finance.ledger", Ct)).ShouldBeTrue();
    }
}
```
> `MaxAttempts` ثابتِ یک کلاس static غیر generic هم‌نام است: `public static class OutboxProcessor { public const int MaxAttempts = 5; }` کنار `OutboxProcessor<TContext>`.

`tests/Dokoon.BuildingBlocks.Infrastructure.IntegrationTests/IdempotencyTests.cs`
```csharp
using Dokoon.BuildingBlocks.Infrastructure.Idempotency;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;

[Collection(nameof(PostgresCollection))]
public sealed class IdempotencyTests(PostgresFixture db) : IAsyncLifetime
{
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 28, 0, 0, 0, TimeSpan.Zero));
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await using var owner = PlatformDbContext.Create(db.Owner);
        await owner.Database.MigrateAsync(Ct); // real migration, run as owner
    }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private IdempotencyStore Store() => new(PlatformDbContext.Create(db.App), _clock);

    [Fact]
    public async Task First_call_starts_then_same_request_replays_stored_response()
    {
        var key = Ids.New().ToString();
        (await Store().BeginAsync("orders:user-1", key, "hash-a", Ct)).ShouldBeOfType<IdempotencyBegin.Started>();
        await Store().CompleteAsync("orders:user-1", key, 201, "{\"id\":\"o1\"}", Ct);

        var replay = (await Store().BeginAsync("orders:user-1", key, "hash-a", Ct)).ShouldBeOfType<IdempotencyBegin.Replay>();
        replay.StatusCode.ShouldBe(201);
        replay.Body.ShouldBe("{\"id\":\"o1\"}");
    }

    [Fact]
    public async Task Same_key_with_different_body_is_a_mismatch()
    {
        var key = Ids.New().ToString();
        await Store().BeginAsync("orders:user-1", key, "hash-a", Ct);
        (await Store().BeginAsync("orders:user-1", key, "hash-b", Ct)).ShouldBeOfType<IdempotencyBegin.Mismatch>();
    }

    [Fact]
    public async Task Concurrent_duplicate_before_completion_is_in_progress()
    {
        var key = Ids.New().ToString();
        await Store().BeginAsync("orders:user-1", key, "hash-a", Ct);
        (await Store().BeginAsync("orders:user-1", key, "hash-a", Ct)).ShouldBeOfType<IdempotencyBegin.InProgress>();
    }

    [Fact]
    public async Task Keys_are_scoped_per_caller()
    {
        var key = Ids.New().ToString();
        await Store().BeginAsync("orders:user-1", key, "hash-a", Ct);
        (await Store().BeginAsync("orders:user-2", key, "hash-a", Ct)).ShouldBeOfType<IdempotencyBegin.Started>();
    }

    [Fact]
    public async Task Expired_key_starts_fresh()
    {
        var key = Ids.New().ToString();
        await Store().BeginAsync("orders:user-1", key, "hash-a", Ct);
        _clock.Advance(IdempotencyStore.Lifetime + TimeSpan.FromSeconds(1));
        (await Store().BeginAsync("orders:user-1", key, "hash-b", Ct)).ShouldBeOfType<IdempotencyBegin.Started>();
    }
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test tests/Dokoon.BuildingBlocks.Infrastructure.IntegrationTests` (Docker باید روشن باشد) → Expected: FAIL (کامپایل: `ModuleDbContext`، `UseDokoonPostgres`، `OutboxProcessor` …؛ و `roles.sql` وجود ندارد).

- [ ] **Step 3: Implement** طبق Interfaces. `PlatformDbContext.Create(string cs)` مثل `TestDbContext.Create`. مهاجرت: `dotnet ef migrations add Platform_Initial -p src/BuildingBlocks/Dokoon.BuildingBlocks.Infrastructure -c PlatformDbContext -o Idempotency/Migrations` (با `IDesignTimeDbContextFactory` که رشته‌ی اتصال را از env `Database__MigrationConnectionString` می‌خواند). `01-roles.sh` همان `roles.sql` را با `psql -v` از env (`DOKOON_OWNER_PASSWORD`، `DOKOON_APP_PASSWORD`، `POSTGRES_DB`) اجرا می‌کند.

- [ ] **Step 4: Run tests to verify they pass** — همان دستور → PASS.

- [ ] **Step 5: Commit** — `feat(platform): add EF Core conventions, outbox/inbox, idempotency store and db roles (KAN-20)`

---

### Task B-05 (KAN-21): Docker، اعتبارسنجی تنظیمات، health

**Files:**
- Create: `Dockerfile`، `deploy/docker-compose.yml`، `src/Bootstrapper/Dokoon.Api/Options/{DatabaseOptions.cs, RedisOptions.cs, StorageOptions.cs, CorsOptions.cs, OptionsRegistration.cs}`، `src/Bootstrapper/Dokoon.Api/Health/*.cs`، `src/Bootstrapper/Dokoon.Api/appsettings.json`
- Test: `tests/Dokoon.Api.Tests/StartupValidationTests.cs`، `tests/Dokoon.Api.Tests/HealthTests.cs`، `tests/Dokoon.RepoTests/{RepoFiles.cs, DockerTests.cs}`

**Interfaces:**
- Consumes: `DokoonApiFactory`, `TestSettings` (B-03).
- Produces:
  - Options با section ثابت: `Database` (`ConnectionString`)، `Redis` (`ConnectionString`)، `Storage` (`Endpoint`, `AccessKey`, `SecretKey`, `Bucket`)، `Cors` (`AllowedOrigins: string[]`). هر کدام `IValidateOptions<T>` با پیام شکست دقیقاً به شکل `"<Section>:<Key> is required"` یا `"<Section>:<Key> <reason>"`، و `ValidateOnStart()`.
  - قاعده‌ی CORS: هر origin باید URL مطلق `https` بدون path و بدون `*` باشد (به‌جز `http://localhost:*` فقط در Development). در Production لیست خالی → شکست.
  - `appsettings.json` (غیرمحرمانه): `Cors:AllowedOrigins` = `https://dokoonapp.ir`، `https://panel.dokoonapp.ir`، `https://courier.dokoonapp.ir`، `https://admin.dokoonapp.ir`، `https://localhost` (Capacitor اندروید).
  - Health: `/health/live` (بدون check، همیشه 200 `Healthy`)، `/health/ready` با checkهای نام‌دار `postgres`، `redis`، `storage` و tag `ready`. هر دو `AllowAnonymous` و بیرون از گروه `/v1`.
  - `tests/Dokoon.RepoTests/RepoFiles.cs`: `RepoFiles.Root`، `RepoFiles.Read(string relativePath)`، `RepoFiles.Yaml(string relativePath) : YamlMappingNode` — B-06/B-09/B-10 از آن استفاده می‌کنند.

- [ ] **Step 1: Write the failing tests**

`tests/Dokoon.Api.Tests/StartupValidationTests.cs`
```csharp
using Dokoon.Api.Tests.Infrastructure;

namespace Dokoon.Api.Tests;

public sealed class StartupValidationTests
{
    private static string AllMessages(Exception e)
    {
        var parts = new List<string>();
        for (Exception? x = e; x is not null; x = x.InnerException)
        {
            parts.Add(x.Message);
            if (x is AggregateException agg) parts.AddRange(agg.InnerExceptions.Select(i => i.Message));
        }
        return string.Join(" | ", parts);
    }

    private static string StartFailure(string env, Dictionary<string, string?> overrides)
    {
        using var f = new DokoonApiFactory(env, overrides);
        return AllMessages(Should.Throw<Exception>(() => f.CreateClient()));
    }

    [Theory]
    [InlineData("Database:ConnectionString")]
    [InlineData("Redis:ConnectionString")]
    [InlineData("Storage:Endpoint")]
    [InlineData("Storage:AccessKey")]
    [InlineData("Storage:SecretKey")]
    [InlineData("Storage:Bucket")]
    public void Missing_required_setting_fails_startup_naming_the_key(string key)
        => StartFailure("Production", new() { [key] = "" }).ShouldContain(key);

    [Fact]
    public void Wildcard_cors_origin_fails_startup()
        => StartFailure("Production", new() { ["Cors:AllowedOrigins:0"] = "*" }).ShouldContain("Cors:AllowedOrigins");

    [Fact]
    public void Plain_http_cors_origin_fails_startup_in_production()
        => StartFailure("Production", new() { ["Cors:AllowedOrigins:0"] = "http://dokoonapp.ir" }).ShouldContain("Cors:AllowedOrigins");

    [Fact]
    public void Valid_settings_start_without_touching_the_database()
    {
        using var f = new DokoonApiFactory("Production");
        Should.NotThrow(() => f.CreateClient());
    }
}
```

`tests/Dokoon.Api.Tests/HealthTests.cs`
```csharp
using System.Net;
using Dokoon.Api.Tests.Infrastructure;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Dokoon.Api.Tests;

public sealed class HealthTests(DokoonApiFactory f) : IClassFixture<DokoonApiFactory>
{
    [Fact]
    public async Task Liveness_is_healthy_without_dependencies()
    {
        var res = await f.Https().GetAsync("/health/live", TestContext.Current.CancellationToken);
        res.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await res.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldBe("Healthy");
    }

    [Fact]
    public void Readiness_checks_database_redis_and_storage()
    {
        var regs = f.Services.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations;
        foreach (var name in new[] { "postgres", "redis", "storage" })
            regs.ShouldContain(r => r.Name == name && r.Tags.Contains("ready"));
    }
}
```

`tests/Dokoon.RepoTests/RepoFiles.cs` + `DockerTests.cs`
```csharp
using YamlDotNet.RepresentationModel;

namespace Dokoon.RepoTests;

public static class RepoFiles
{
    public static string Root { get; } = FindRoot();
    public static string Read(string rel) => File.ReadAllText(Path.Combine(Root, rel));
    public static YamlMappingNode Yaml(string rel)
    {
        var s = new YamlStream();
        s.Load(new StringReader(Read(rel)));
        return (YamlMappingNode)s.Documents[0].RootNode;
    }
    private static string FindRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "Dokoon.slnx"))) d = d.Parent;
        return d?.FullName ?? throw new DirectoryNotFoundException("Dokoon.slnx not found");
    }
}

public sealed class DockerTests
{
    private static readonly string Dockerfile = RepoFiles.Read("Dockerfile");
    private static YamlMappingNode Services => (YamlMappingNode)RepoFiles.Yaml("deploy/docker-compose.yml")["services"];

    [Fact]
    public void Dockerfile_is_multi_stage_with_chiseled_runtime()
    {
        var froms = Dockerfile.Split('\n').Where(l => l.TrimStart().StartsWith("FROM ", StringComparison.OrdinalIgnoreCase)).ToArray();
        froms.Length.ShouldBeGreaterThanOrEqualTo(2);
        froms[^1].ShouldContain("chiseled");
        froms.ShouldAllBe(l => !l.Contains(":latest"));
    }

    [Fact]
    public void Dockerfile_runs_as_non_root_and_has_no_secret_build_args()
    {
        Dockerfile.ShouldMatch(@"(?m)^USER\s+(app|\$APP_UID|1654)\s*$");
        Dockerfile.ShouldNotMatch(@"(?im)^(ARG|ENV)\s+\S*(PASSWORD|SECRET|TOKEN|KEY)\S*");
    }

    [Fact]
    public void Compose_has_all_services()
        => Services.Children.Keys.Select(k => k.ToString())
            .ShouldBe(["api", "postgis", "redis", "minio", "loki", "grafana"], ignoreOrder: true);

    [Theory]
    [InlineData("postgis")]
    [InlineData("redis")]
    public void Data_stores_do_not_publish_ports(string service)
        => ((YamlMappingNode)Services[service]).Children.ContainsKey("ports").ShouldBeFalse();

    [Fact]
    public void Images_are_pinned()
    {
        foreach (var (_, svc) in Services.Children)
            if (((YamlMappingNode)svc).Children.TryGetValue("image", out var image))
                image.ToString().ShouldMatch(@":[0-9][^:]*$", $"unpinned image {image}");
    }

    [Fact]
    public void Compose_takes_secrets_from_env_file_only()
        => RepoFiles.Read("deploy/docker-compose.yml").ShouldNotMatch(@"(?i)(PASSWORD|SECRET)\s*[:=]\s*(?!\$\{)[^\s]+");

    [Fact]
    public void Postgis_runs_role_init_scripts()
        => RepoFiles.Read("deploy/docker-compose.yml").ShouldContain("./db/init:/docker-entrypoint-initdb.d");
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test tests/Dokoon.Api.Tests tests/Dokoon.RepoTests` → Expected: FAIL (startup بدون اعتبارسنجی بالا می‌آید؛ `/health/live` 404؛ `Dockerfile` پیدا نمی‌شود).

- [ ] **Step 3: Implement** — Dockerfile: `mcr.microsoft.com/dotnet/sdk:10.0` (restore با کپی جداگانه‌ی csproj/props برای کش) → `dotnet publish -c Release --no-restore` → `mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled`، `USER $APP_UID`، `EXPOSE 8080`. مرحله‌ی جدای `migrations` در Dockerfile که `dotnet ef migrations bundle` می‌سازد (هدف `--target migrations`). compose: `env_file: ../.env`، `postgis/postgis:17-3.5`، `redis:7.4-alpine` با `--requirepass ${REDIS_PASSWORD}`، `minio/minio:RELEASE.<pinned>`، `grafana/loki:<pinned>`، `grafana/grafana:<pinned>`؛ فقط `api` (8080) و `grafana` (3000، bind روی `127.0.0.1`) پورت دارند؛ healthcheck برای همه.

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test tests/Dokoon.Api.Tests tests/Dokoon.RepoTests` → PASS.
Run (دستی): `cp .env.example .env` (و پر کردن `CHANGE_ME`ها با مقادیر محلی)، `docker compose -f deploy/docker-compose.yml up -d --build --wait` و `curl -fsS http://localhost:8080/health/ready` → `Healthy`.

- [ ] **Step 5: Commit** — `feat(platform): add docker image, compose stack, fail-closed options and health checks (KAN-21)`

---

### Task B-06 (KAN-22): مشاهده‌پذیری

**Files:**
- Create: `src/BuildingBlocks/Dokoon.BuildingBlocks.Web/Observability/{SensitiveData.cs, SensitivePropertyMasker.cs, CorrelationIdMiddleware.cs, SerilogSetup.cs}`، `deploy/loki/loki.yml`، `deploy/grafana/provisioning/{datasources/loki.yml, dashboards/dashboards.yml}`، `deploy/grafana/dashboards/api-overview.json`
- Modify: `Program.cs`، `TestModule.cs` (endpoint `/log-phone`)
- Test: `tests/Dokoon.BuildingBlocks.Web.Tests/SensitiveDataTests.cs`، `tests/Dokoon.Api.Tests/ObservabilityTests.cs`، `tests/Dokoon.RepoTests/DashboardTests.cs`

**Interfaces:**
- Produces:
  - `public static class SensitiveData { string MaskPhone(string? value); const string Redacted = "***"; }` — ورودی بعد از نرمال‌سازی ۱۱ رقمی `09…` → `0912***6789`، هر چیز دیگر → `***`.
  - `public sealed class SensitivePropertyMasker : ILogEventEnricher` — propertyهای با نام (case-insensitive) `Phone`, `PhoneNumber`, `Mobile` → `MaskPhone`؛ `Address`, `Token`, `AccessToken`, `RefreshToken`, `Code`, `Otp`, `OtpCode`, `Password`, `Secret`, `Authorization`, `Sheba`, `NationalId` → `***`.
  - `CorrelationIdMiddleware`: هدر `X-Correlation-Id`؛ مقدار معتبر = `^[A-Za-z0-9-]{1,64}$`؛ نامعتبر یا خالی → `Guid.NewGuid().ToString("N")`؛ در پاسخ برگردانده و در `LogContext` با نام `CorrelationId` push می‌شود.
  - `services.AddDokoonSerilog()` با `ReadFrom.Configuration` + `ReadFrom.Services(sp)` + enricherها (`CorrelationId`، `SensitivePropertyMasker`، `Module` اگر وجود دارد) + sink Loki وقتی `Serilog:LokiUrl` تنظیم شده؛ request logging با template `HTTP {RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0.0} ms` (بدون query string).

- [ ] **Step 1: Write the failing tests**

`tests/Dokoon.BuildingBlocks.Web.Tests/SensitiveDataTests.cs`
```csharp
using Dokoon.BuildingBlocks.Web.Observability;
using Serilog.Events;
using Serilog.Parsing;

namespace Dokoon.BuildingBlocks.Web.Tests;

public sealed class SensitiveDataTests
{
    [Theory]
    [InlineData("09123456789", "0912***6789")]
    [InlineData("۰۹۱۲۳۴۵۶۷۸۹", "0912***6789")]
    [InlineData("123", "***")]
    [InlineData(null, "***")]
    public void Masks_phone(string? input, string expected) => SensitiveData.MaskPhone(input).ShouldBe(expected);

    [Theory]
    [InlineData("Phone", "09123456789", "0912***6789")]
    [InlineData("phoneNumber", "09123456789", "0912***6789")]
    [InlineData("Token", "abc.def", "***")]
    [InlineData("RefreshToken", "r-1", "***")]
    [InlineData("OtpCode", "1234", "***")]
    [InlineData("Address", "Tehran, Valiasr 12", "***")]
    [InlineData("OrderId", "o-1", "o-1")]
    public void Enricher_masks_sensitive_properties(string name, string value, string expected)
    {
        var evt = new LogEvent(DateTimeOffset.UtcNow, LogEventLevel.Information, null,
            new MessageTemplateParser().Parse($"x {{{name}}}"), [new LogEventProperty(name, new ScalarValue(value))]);

        new SensitivePropertyMasker().Enrich(evt, new NullPropertyFactory());

        ((ScalarValue)evt.Properties[name]).Value.ShouldBe(expected);
    }

    private sealed class NullPropertyFactory : Serilog.Core.ILogEventPropertyFactory
    {
        public LogEventProperty CreateProperty(string name, object? value, bool destructureObjects = false) => new(name, new ScalarValue(value));
    }
}
```

`tests/Dokoon.Api.Tests/ObservabilityTests.cs`
```csharp
using Dokoon.Api.Tests.Infrastructure;
using Serilog.Events;

namespace Dokoon.Api.Tests;

public sealed class ObservabilityTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Generates_correlation_id_when_absent()
    {
        using var f = new DokoonApiFactory();
        var res = await f.Https().GetAsync("/v1/__test/ok", Ct);
        res.Headers.GetValues("X-Correlation-Id").Single().ShouldMatch("^[a-f0-9]{32}$");
    }

    [Fact]
    public async Task Echoes_valid_correlation_id_and_logs_it()
    {
        using var f = new DokoonApiFactory();
        var req = new HttpRequestMessage(HttpMethod.Get, "/v1/__test/ok") { Headers = { { "X-Correlation-Id", "abc-123" } } };
        var res = await f.Https().SendAsync(req, Ct);

        res.Headers.GetValues("X-Correlation-Id").Single().ShouldBe("abc-123");
        f.Logs.Events.ShouldContain(e => e.Properties.ContainsKey("CorrelationId")
            && ((ScalarValue)e.Properties["CorrelationId"]).Value!.ToString() == "abc-123");
    }

    [Theory]
    [InlineData("has space")]
    [InlineData("semi;colon")]
    [InlineData("toolong-aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public async Task Invalid_correlation_id_is_replaced(string bad)
    {
        using var f = new DokoonApiFactory();
        var req = new HttpRequestMessage(HttpMethod.Get, "/v1/__test/ok");
        req.Headers.TryAddWithoutValidation("X-Correlation-Id", bad);
        var res = await f.Https().SendAsync(req, Ct);

        res.Headers.GetValues("X-Correlation-Id").Single().ShouldMatch("^[a-f0-9]{32}$");
        f.Logs.Rendered.ShouldNotContain(r => r.Contains(bad));
    }

    [Fact]
    public async Task Phone_numbers_are_masked_in_logs()
    {
        using var f = new DokoonApiFactory();
        await f.Https().GetAsync("/v1/__test/log-phone", Ct);
        f.Logs.Rendered.ShouldContain(r => r.Contains("0912***6789"));
        f.Logs.Rendered.ShouldNotContain(r => r.Contains("09123456789"));
    }

    [Fact]
    public async Task Query_strings_never_reach_the_logs()
    {
        using var f = new DokoonApiFactory();
        await f.Https().GetAsync("/v1/__test/ok?token=abc123secret", Ct);
        f.Logs.Events.ShouldContain(e => e.MessageTemplate.Text.StartsWith("HTTP "));
        f.Logs.Rendered.ShouldNotContain(r => r.Contains("abc123secret"));
    }
}
```
به `TestModule.MapEndpoints` اضافه کن:
```csharp
g.MapGet("/log-phone", (ILogger<TestModule> log) => { log.LogInformation("Login attempt for {Phone}", "09123456789"); return Results.Ok(); }).AllowAnonymous();
```

`tests/Dokoon.RepoTests/DashboardTests.cs`
```csharp
using System.Text.Json;

namespace Dokoon.RepoTests;

public sealed class DashboardTests
{
    [Fact]
    public void Api_dashboard_is_valid_json_with_core_panels()
    {
        using var doc = JsonDocument.Parse(RepoFiles.Read("deploy/grafana/dashboards/api-overview.json"));
        var titles = doc.RootElement.GetProperty("panels").EnumerateArray().Select(p => p.GetProperty("title").GetString()).ToArray();
        titles.ShouldContain("Error rate (5xx)");
        titles.ShouldContain("Request latency p95");
        titles.ShouldContain("Rate-limited requests (429)");
        titles.ShouldContain("Warnings by source");
    }

    [Fact]
    public void Grafana_provisions_loki_datasource()
        => RepoFiles.Read("deploy/grafana/provisioning/datasources/loki.yml").ShouldContain("http://loki:3100");
}
```

- [ ] **Step 2: Run tests to verify they fail** — `dotnet test` → FAIL (`SensitiveData` تعریف نشده؛ هدر correlation وجود ندارد؛ فایل dashboard نیست).

- [ ] **Step 3: Implement** طبق Interfaces. CorrelationIdMiddleware بیرونی‌ترین middleware برنامه (بعد از forwarded headers). پنل‌ها روی LogQL از label‌های `app="dokoon-api"`.

- [ ] **Step 4: Run tests to verify they pass** — `dotnet test` → PASS. (دستی: با compose بالا، لاگ در Grafana → Explore → Loki دیده شود.)

- [ ] **Step 5: Commit** — `feat(platform): add serilog to loki, correlation id, pii masking and base dashboard (KAN-22)`

---

### Task B-07 (KAN-23): مستندات API (OpenAPI + Scalar) و چارچوب تست قرارداد

**Files:**
- Create: `src/BuildingBlocks/Dokoon.BuildingBlocks.Web/OpenApi/{DokoonOpenApi.cs, ErrorSchemaTransformer.cs, EndpointConventions.cs}`، `contracts/contracts.lock`، `scripts/fetch-contracts.sh`، `tests/Dokoon.ContractTests/{ContractDocument.cs, ErrorContractTests.cs}`
- Modify: `Program.cs`
- Test: `tests/Dokoon.Api.Tests/ApiDocsTests.cs`، `tests/Dokoon.ContractTests/*.cs`

**Interfaces:**
- Produces:
  - `services.AddDokoonOpenApi()` — سند `v1` روی `/openapi/v1.json`، `servers[0].url = "/v1"`، schema کامپوننت `Error` (`required: [code, message]`، `code: string`، `message: string`، `details: object`)؛ `app.MapDokoonApiDocs()` — Development: `AllowAnonymous`؛ غیر از Development: `RequireAuthorization(AuthorizationPolicies.Admin)` (در E0 هیچ‌کس این policy را ندارد → 401، fail closed).
  - `public static class AuthorizationPolicies { public const string Admin = "admin"; }` (در Web).
  - `public static RouteHandlerBuilder WithStandardErrors(this RouteHandlerBuilder b)` — `ProducesProblem` برای 401، 403، 429، 500 (همه‌ی endpointهای E1 به بعد).
  - `contracts/contracts.lock` (key=value): `repo=AmirSalekcode/dokoon-customer`، `ref=bae8d87e30198f1c6e9f944904496a7698c4176a`، `customer=contract/dokoon-openapi.yaml`، `restaurant=restaurant/dokoon-restaurant-openapi.yaml`، `courier=courier/dokoon-courier-openapi.yaml`.
  - `scripts/fetch-contracts.sh` → `contracts/{customer,restaurant,courier}.yaml`؛ اگر `../frontend/.git` هست `git -C ../frontend show <ref>:<path>`، وگرنه `gh api repos/<repo>/contents/<path>?ref=<ref>` با `GH_TOKEN` (در CI: secret `CONTRACTS_READ_TOKEN`). هر خطا → exit 1.
  - `public sealed class ContractDocument { static ContractDocument Load(string name); EvaluationResults Validate(string schemaName, JsonNode instance); }` — YAML→JsonNode، ثبت سند با base URI تا `$ref: '#/components/schemas/X'` حل شود، ارزیابی با JsonSchema.Net (draft 2020-12). فایل نبود → `FileNotFoundException` با پیام «run scripts/fetch-contracts.sh».

- [ ] **Step 1: Write the failing tests**

`tests/Dokoon.Api.Tests/ApiDocsTests.cs`
```csharp
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.Tests.Infrastructure;

namespace Dokoon.Api.Tests;

public sealed class ApiDocsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Development_serves_openapi_document_with_v1_server_and_error_schema()
    {
        using var f = new DokoonApiFactory("Development");
        var doc = await f.Https().GetFromJsonAsync<JsonElement>("/openapi/v1.json", Ct);

        doc.GetProperty("openapi").GetString()!.ShouldStartWith("3.1");
        doc.GetProperty("servers")[0].GetProperty("url").GetString().ShouldBe("/v1");
        var error = doc.GetProperty("components").GetProperty("schemas").GetProperty("Error");
        error.GetProperty("required").EnumerateArray().Select(x => x.GetString()).ShouldBe(["code", "message"], ignoreOrder: true);
    }

    [Fact]
    public async Task Development_serves_scalar()
    {
        using var f = new DokoonApiFactory("Development");
        var res = await f.Https(redirects: true).GetAsync("/scalar", Ct);
        res.StatusCode.ShouldBe(HttpStatusCode.OK);
        res.Content.Headers.ContentType!.MediaType.ShouldBe("text/html");
    }

    [Theory]
    [InlineData("/openapi/v1.json")]
    [InlineData("/scalar")]
    public async Task Production_docs_require_admin(string path)
    {
        using var f = new DokoonApiFactory("Production");
        var res = await f.Https().GetAsync(path, Ct);
        res.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await res.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString().ShouldBe("UNAUTHORIZED");
    }
}
```

`tests/Dokoon.ContractTests/ErrorContractTests.cs`
```csharp
using System.Text.Json.Nodes;
using Dokoon.Api.Tests.Infrastructure;

namespace Dokoon.ContractTests;

public sealed class ErrorContractTests(DokoonApiFactory f) : IClassFixture<DokoonApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("customer")]
    [InlineData("restaurant")]
    [InlineData("courier")]
    public void Contract_files_are_present(string name) => Should.NotThrow(() => ContractDocument.Load(name));

    [Fact]
    public async Task Not_found_body_matches_customer_error_schema()
    {
        var res = await f.Https().GetAsync("/v1/does-not-exist", Ct);
        var body = JsonNode.Parse(await res.Content.ReadAsStringAsync(Ct))!;
        ContractDocument.Load("customer").Validate("Error", body).IsValid.ShouldBeTrue();
    }

    [Fact]
    public void Validator_rejects_a_body_missing_required_fields()
        => ContractDocument.Load("customer").Validate("Error", JsonNode.Parse("""{"message":"x"}""")!).IsValid.ShouldBeFalse();

    [Fact]
    public void Validator_resolves_component_refs()
    {
        var page = JsonNode.Parse("""{"items":[{"bogus":1}],"nextCursor":null}""")!;
        Should.NotThrow(() => ContractDocument.Load("customer").Validate("RestaurantPage", page));
    }
}
```
> `Dokoon.ContractTests` به `Dokoon.Api.Tests` ارجاع پروژه‌ای دارد تا از `DokoonApiFactory` استفاده کند.

- [ ] **Step 2: Run tests to verify they fail** — `bash scripts/fetch-contracts.sh` (باید شکست بخورد چون وجود ندارد) سپس `dotnet test tests/Dokoon.Api.Tests tests/Dokoon.ContractTests` → FAIL (`/openapi/v1.json` 404؛ `ContractDocument` تعریف نشده).

- [ ] **Step 3: Implement** طبق Interfaces. پکیج‌ها: `Microsoft.AspNetCore.OpenApi`، `Scalar.AspNetCore`، `JsonSchema.Net`، `YamlDotNet`.

- [ ] **Step 4: Run tests to verify they pass** — `bash scripts/fetch-contracts.sh && dotnet test` → PASS.

- [ ] **Step 5: Commit** — `feat(platform): add openapi with scalar behind admin and contract test harness (KAN-23)`

---

### Task B-08 (KAN-24): امنیت پایه و guard-railها

**Files:**
- Create: `src/BuildingBlocks/Dokoon.BuildingBlocks.Web/Security/{SecurityHeadersMiddleware.cs, RateLimitPolicies.cs, RateLimitingSetup.cs, CorsSetup.cs, HttpsSetup.cs, SessionCookie.cs, CookieCsrfFilter.cs}`
- Modify: `Program.cs` (ترتیب middleware پایین)، `TestModule.cs`
- Test: `tests/Dokoon.Api.Tests/Security/{HeaderTests.cs, CorsTests.cs, RateLimitTests.cs, HttpsTests.cs, CsrfTests.cs, AuthorizationGuardRailTests.cs}`

**Interfaces:**
- Consumes: `AuthorizationPolicies.Admin` (B-07)، `CommonErrors` (B-02)، `CorsOptions` (B-05)، `DokoonApiFactory` (B-03).
- Produces:
  - ترتیب middleware (یک‌بار، در `Program.cs`): ForwardedHeaders → CorrelationId → HttpsRedirection/HSTS (غیر از Development؛ `/health/*` معاف) → SecurityHeaders (`Response.OnStarting`) → ExceptionHandler → StatusCodePages → Serilog request logging → CORS → RateLimiter → Authentication → Authorization → endpoints.
  - هدرها روی **همه‌ی** پاسخ‌ها (جدول baseline قانون ۱۲): `Content-Security-Policy: default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'`، `X-Content-Type-Options: nosniff`، `X-Frame-Options: DENY`، `Referrer-Policy: no-referrer`، `Permissions-Policy: camera=(), microphone=(), geolocation=(), payment=(), usb=()`، `Cross-Origin-Opener-Policy: same-origin`، `Cache-Control: no-store`؛ HSTS `max-age=31536000; includeSubDomains` فقط روی HTTPS و غیر از Development؛ بدون `Server`. استثنا: مسیر `/scalar` در Development CSP جدا (اجازه‌ی script/style خودش) — فقط همان مسیر.
  - `public static class RateLimitPolicies { const string General = "general"; const string Public = "public"; const string Otp = "otp"; const string Auth = "auth"; const string Promo = "promo"; const string Review = "review"; const string PartnerRequest = "partner-request"; }` — بودجه‌ها در دقیقه از `RateLimiting:Budgets:<Name>` (پیش‌فرض: General 300، Public 120، Otp 10، Auth 10، Promo 10، Review 10، PartnerRequest 5)؛ global limiter = General، partition بر اساس IP کلاینت (بعد از forwarded headers)؛ `/health/*` بدون محدودیت. رد: 429، `Retry-After`، ProblemDetails `RATE_LIMITED`، لاگ Warning با template `Rate limit exceeded for {Policy} on {Path}`.
  - ForwardedHeaders: `XForwardedFor | XForwardedProto`، `KnownProxies` فقط از `ForwardedHeaders:KnownProxies` (پیش‌فرض‌های loopback پاک می‌شوند)، `ForwardLimit = 1`.
  - CORS: policy پیش‌فرض با `WithOrigins(CorsOptions.AllowedOrigins)`، `AllowCredentials()`، متدها `GET, POST, PUT, PATCH, DELETE`، هدرها `Authorization, Content-Type, Idempotency-Key, X-XSRF-TOKEN, X-Correlation-Id`، expose `X-Correlation-Id, Retry-After`.
  - `public static class SessionCookie { const string Name = "__Host-dokoon_session"; const string CsrfCookie = "__Host-dokoon_xsrf"; const string CsrfHeader = "X-XSRF-TOKEN"; }`؛ `AddAntiforgery` با همین نام‌ها (`Secure`, `HttpOnly`, `SameSite=Strict`).
  - `CookieCsrfFilter : IEndpointFilter` — روی گروه `/v1` اعمال می‌شود. فقط وقتی فعال است که متد ناامن (POST/PUT/PATCH/DELETE) **و** کوکی `SessionCookie.Name` موجود **و** هدر `Authorization` غایب باشد. شرط عبور: `Origin` در allow-list، `Content-Type` = `application/json` (وقتی بدنه دارد)، `IAntiforgery.ValidateRequestAsync` موفق. رد: 403 `FORBIDDEN` + لاگ Warning `CSRF validation failed: {Reason}`.

- [ ] **Step 1: Write the failing tests**

به `TestModule.MapEndpoints` اضافه کن:
```csharp
g.MapPost("/state", () => Results.Ok()).AllowAnonymous();
g.MapGet("/csrf", (IAntiforgery af, HttpContext ctx) => Results.Ok(new { token = af.GetAndStoreTokens(ctx).RequestToken })).AllowAnonymous();
g.MapGet("/otp", () => Results.Ok()).RequireRateLimiting(RateLimitPolicies.Otp).AllowAnonymous();
```

`tests/Dokoon.Api.Tests/Security/HeaderTests.cs`
```csharp
using System.Net;
using Dokoon.Api.Tests.Infrastructure;

namespace Dokoon.Api.Tests.Security;

public sealed class HeaderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly Dictionary<string, string> Expected = new()
    {
        ["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'",
        ["X-Content-Type-Options"] = "nosniff",
        ["X-Frame-Options"] = "DENY",
        ["Referrer-Policy"] = "no-referrer",
        ["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=()",
        ["Cross-Origin-Opener-Policy"] = "same-origin",
    };

    private static void AssertSecurityHeaders(HttpResponseMessage res)
    {
        foreach (var (name, value) in Expected)
            res.Headers.TryGetValues(name, out var v).ShouldBeTrue($"{name} missing on {(int)res.StatusCode}");
        foreach (var (name, value) in Expected)
            res.Headers.GetValues(name).Single().ShouldBe(value);
        res.Headers.CacheControl!.NoStore.ShouldBeTrue();
        res.Headers.Contains("Server").ShouldBeFalse();
    }

    [Theory]
    [InlineData("/v1/__test/ok", 200)]
    [InlineData("/v1/does-not-exist", 404)]
    [InlineData("/v1/__test/throw", 500)]
    [InlineData("/v1/__test/protected", 401)]
    [InlineData("/health/live", 200)]
    public async Task Every_response_carries_security_headers(string path, int status)
    {
        using var f = new DokoonApiFactory("Production");
        var res = await f.Https().GetAsync(path, Ct);
        ((int)res.StatusCode).ShouldBe(status);
        AssertSecurityHeaders(res);
    }

    [Fact]
    public async Task Rate_limited_response_carries_security_headers()
    {
        using var f = new DokoonApiFactory("Production", new() { ["RateLimiting:Budgets:General"] = "1" });
        var c = f.Https();
        await c.GetAsync("/v1/__test/ok", Ct);
        var res = await c.GetAsync("/v1/__test/ok", Ct);
        res.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        AssertSecurityHeaders(res);
    }

    [Fact]
    public async Task Hsts_is_sent_on_https_outside_development_only()
    {
        using var prod = new DokoonApiFactory("Production");
        (await prod.Https().GetAsync("/v1/__test/ok", Ct)).Headers.GetValues("Strict-Transport-Security").Single()
            .ShouldBe("max-age=31536000; includeSubDomains");

        using var dev = new DokoonApiFactory("Development");
        (await dev.Https().GetAsync("/v1/__test/ok", Ct)).Headers.Contains("Strict-Transport-Security").ShouldBeFalse();
    }
}
```

`tests/Dokoon.Api.Tests/Security/HttpsTests.cs`
```csharp
using System.Net;
using Dokoon.Api.Tests.Infrastructure;

namespace Dokoon.Api.Tests.Security;

public sealed class HttpsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Plain_http_is_redirected_permanently_in_production()
    {
        using var f = new DokoonApiFactory("Production");
        var res = await f.Http().GetAsync("/v1/__test/ok", Ct);
        res.StatusCode.ShouldBe(HttpStatusCode.PermanentRedirect);
        res.Headers.Location!.Scheme.ShouldBe("https");
    }

    [Fact]
    public async Task Health_probe_over_http_is_not_redirected()
    {
        using var f = new DokoonApiFactory("Production");
        (await f.Http().GetAsync("/health/live", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Forwarded_proto_from_untrusted_peer_is_ignored()
    {
        using var f = new DokoonApiFactory("Production", new() { ["ForwardedHeaders:KnownProxies:0"] = "10.0.0.1" });
        var req = new HttpRequestMessage(HttpMethod.Get, "/v1/__test/ok")
            { Headers = { { "X-Forwarded-Proto", "https" }, { "X-Test-Remote-IP", "203.0.113.9" } } };
        (await f.Http().SendAsync(req, Ct)).StatusCode.ShouldBe(HttpStatusCode.PermanentRedirect);
    }

    [Fact]
    public async Task Forwarded_proto_from_trusted_proxy_is_honoured()
    {
        using var f = new DokoonApiFactory("Production", new() { ["ForwardedHeaders:KnownProxies:0"] = "10.0.0.1" });
        var req = new HttpRequestMessage(HttpMethod.Get, "/v1/__test/ok")
            { Headers = { { "X-Forwarded-Proto", "https" }, { "X-Test-Remote-IP", "10.0.0.1" } } };
        (await f.Http().SendAsync(req, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
```

`tests/Dokoon.Api.Tests/Security/CorsTests.cs`
```csharp
using Dokoon.Api.Tests.Infrastructure;

namespace Dokoon.Api.Tests.Security;

public sealed class CorsTests(DokoonApiFactory f) : IClassFixture<DokoonApiFactory>
{
    private async Task<HttpResponseMessage> Preflight(string origin)
    {
        var req = new HttpRequestMessage(HttpMethod.Options, "/v1/__test/ok");
        req.Headers.Add("Origin", origin);
        req.Headers.Add("Access-Control-Request-Method", "POST");
        req.Headers.Add("Access-Control-Request-Headers", "authorization,content-type,idempotency-key");
        return await f.Https().SendAsync(req, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("https://dokoonapp.ir")]
    [InlineData("https://panel.dokoonapp.ir")]
    [InlineData("https://courier.dokoonapp.ir")]
    [InlineData("https://admin.dokoonapp.ir")]
    public async Task Allowed_origin_gets_cors_headers(string origin)
    {
        var res = await Preflight(origin);
        res.Headers.GetValues("Access-Control-Allow-Origin").Single().ShouldBe(origin);
        res.Headers.GetValues("Access-Control-Allow-Credentials").Single().ShouldBe("true");
    }

    [Fact]
    public async Task Cors_allows_capacitor_android_origin()
        => (await Preflight("https://localhost")).Headers.GetValues("Access-Control-Allow-Origin").Single().ShouldBe("https://localhost");

    [Theory]
    [InlineData("https://evil.example")]
    [InlineData("https://dokoonapp.ir.evil.example")]
    [InlineData("http://dokoonapp.ir")]
    [InlineData("null")]
    public async Task Unknown_origin_gets_no_cors_headers(string origin)
        => (await Preflight(origin)).Headers.Contains("Access-Control-Allow-Origin").ShouldBeFalse();
}
```

`tests/Dokoon.Api.Tests/Security/RateLimitTests.cs`
```csharp
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.Tests.Infrastructure;
using Serilog.Events;

namespace Dokoon.Api.Tests.Security;

public sealed class RateLimitTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Third_call_over_budget_gets_contract_429()
    {
        using var f = new DokoonApiFactory("Production", new() { ["RateLimiting:Budgets:General"] = "2" });
        var c = f.Https();
        (await c.GetAsync("/v1/__test/ok", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await c.GetAsync("/v1/__test/ok", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var res = await c.GetAsync("/v1/__test/ok", Ct);
        res.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        int.Parse(res.Headers.GetValues("Retry-After").Single()).ShouldBeGreaterThan(0);
        var body = await res.Content.ReadFromJsonAsync<JsonElement>(Ct);
        body.GetProperty("code").GetString().ShouldBe("RATE_LIMITED");
        f.Logs.Events.ShouldContain(e => e.Level == LogEventLevel.Warning && e.MessageTemplate.Text.StartsWith("Rate limit exceeded"));
    }

    [Fact]
    public async Task Health_is_never_limited()
    {
        using var f = new DokoonApiFactory("Production", new() { ["RateLimiting:Budgets:General"] = "1" });
        var c = f.Https();
        for (var i = 0; i < 5; i++) (await c.GetAsync("/health/live", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Named_policy_applies_on_top_of_global()
    {
        using var f = new DokoonApiFactory("Production", new() { ["RateLimiting:Budgets:Otp"] = "1" });
        var c = f.Https();
        (await c.GetAsync("/v1/__test/otp", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await c.GetAsync("/v1/__test/otp", Ct)).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        (await c.GetAsync("/v1/__test/ok", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task RateLimit_partitions_by_forwarded_ip_only_from_trusted_proxy()
    {
        using var f = new DokoonApiFactory("Production", new()
        {
            ["RateLimiting:Budgets:General"] = "1",
            ["ForwardedHeaders:KnownProxies:0"] = "10.0.0.1",
        });
        var c = f.Https();
        HttpRequestMessage Req(string peer, string xff) => new(HttpMethod.Get, "/v1/__test/ok")
            { Headers = { { "X-Test-Remote-IP", peer }, { "X-Forwarded-For", xff } } };

        // Behind the trusted proxy: two real clients get separate budgets.
        (await c.SendAsync(Req("10.0.0.1", "198.51.100.1"), Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await c.SendAsync(Req("10.0.0.1", "198.51.100.2"), Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // An untrusted peer cannot escape its budget by rotating X-Forwarded-For.
        (await c.SendAsync(Req("203.0.113.9", "198.51.100.3"), Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await c.SendAsync(Req("203.0.113.9", "198.51.100.4"), Ct)).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }
}
```

`tests/Dokoon.Api.Tests/Security/CsrfTests.cs`
```csharp
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Dokoon.Api.Tests.Infrastructure;
using Dokoon.BuildingBlocks.Web.Security;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Dokoon.Api.Tests.Security;

public sealed class CsrfTests
{
    private const string Allowed = "https://dokoonapp.ir";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(HttpClient Client, string Token)> SignedInBrowser(DokoonApiFactory f)
    {
        // Cookies are managed by hand so the session cookie and the antiforgery cookie travel together.
        var c = f.CreateClient(new WebApplicationFactoryClientOptions
            { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = false });
        var res = await c.GetAsync("/v1/__test/csrf", Ct);
        var token = (await res.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("token").GetString()!;
        var xsrf = res.Headers.GetValues("Set-Cookie").Single(h => h.StartsWith(SessionCookie.CsrfCookie + "=")).Split(';')[0];
        c.DefaultRequestHeaders.Add("Cookie", $"{xsrf}; {SessionCookie.Name}=opaque-test-session");
        return (c, token);
    }

    private static HttpRequestMessage Post(string? origin, string? token, string contentType = "application/json")
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "/v1/__test/state") { Content = new StringContent("{}", Encoding.UTF8, contentType) };
        if (origin is not null) req.Headers.Add("Origin", origin);
        if (token is not null) req.Headers.Add(SessionCookie.CsrfHeader, token);
        return req;
    }

    [Fact]
    public async Task Cookie_request_with_valid_token_origin_and_json_passes()
    {
        using var f = new DokoonApiFactory("Production");
        var (c, token) = await SignedInBrowser(f);
        (await c.SendAsync(Post(Allowed, token), Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    public static TheoryData<string?, bool, string> Refused => new()
    {
        { Allowed, false, "application/json" },                         // no token
        { "https://evil.example", true, "application/json" },           // foreign origin
        { null, true, "application/json" },                             // no origin
        { Allowed, true, "application/x-www-form-urlencoded" },         // form post
    };

    [Theory]
    [MemberData(nameof(Refused))]
    public async Task Cookie_request_is_refused(string? origin, bool withToken, string contentType)
    {
        using var f = new DokoonApiFactory("Production");
        var (c, token) = await SignedInBrowser(f);

        var res = await c.SendAsync(Post(origin, withToken ? token : null, contentType), Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await res.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString().ShouldBe("FORBIDDEN");
        f.Logs.Rendered.ShouldContain(r => r.StartsWith("CSRF validation failed"));
    }

    [Fact]
    public async Task Bearer_request_without_cookie_is_not_subject_to_csrf()
    {
        using var f = new DokoonApiFactory("Production");
        var req = Post(origin: null, token: null);
        req.Headers.Authorization = new("Bearer", "opaque-test-token");
        (await f.Https().SendAsync(req, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
```

`tests/Dokoon.Api.Tests/Security/AuthorizationGuardRailTests.cs`
```csharp
using System.Net;
using Dokoon.Api.Tests.Infrastructure;
using Dokoon.BuildingBlocks.Web;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.Tests.Security;

public sealed class AuthorizationGuardRailTests
{
    [Fact]
    public async Task Endpoints_without_explicit_anonymous_are_denied_by_default()
    {
        using var f = new DokoonApiFactory("Production");
        (await f.Https().GetAsync("/v1/__test/protected", TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    public void Every_admin_route_requires_admin_policy(string environment)
    {
        using var f = new DokoonApiFactory(environment);
        _ = f.CreateClient();
        var endpoints = f.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>();

        var admin = endpoints.Where(e => e.RoutePattern.RawText!.TrimStart('/').StartsWith("v1/admin")
                                      || e.RoutePattern.RawText!.TrimStart('/').StartsWith("admin")).ToArray();
        foreach (var e in admin)
        {
            e.Metadata.GetMetadata<IAllowAnonymous>().ShouldBeNull(e.RoutePattern.RawText);
            e.Metadata.GetOrderedMetadata<IAuthorizeData>().ShouldContain(a => a.Policy == AuthorizationPolicies.Admin, e.RoutePattern.RawText);
        }
    }

    [Fact]
    public void Production_api_docs_require_admin_policy()
    {
        using var f = new DokoonApiFactory("Production");
        _ = f.CreateClient();
        var docs = f.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText!.Contains("openapi") || e.RoutePattern.RawText!.Contains("scalar")).ToArray();
        docs.ShouldNotBeEmpty();
        docs.ShouldAllBe(e => e.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(a => a.Policy == AuthorizationPolicies.Admin));
    }
}
```
> `Every_admin_route_requires_admin_policy` در E0 به‌طور طبیعی سبز است (هنوز مسیر ادمین نیست)؛ نگهبان دائمی برای E1+ است. بقیه‌ی تست‌های این تسک باید قرمز شوند.

- [ ] **Step 2: Run tests to verify they fail** — `dotnet test tests/Dokoon.Api.Tests --filter "FullyQualifiedName~Security"` → FAIL (هدرها نیست، CORS/rate limit/CSRF پیکربندی نشده، `SessionCookie`/`RateLimitPolicies` تعریف نشده).

- [ ] **Step 3: Implement** طبق Interfaces و ترتیب middleware. `AddServerHeader = false` روی Kestrel. معافیت `/health/*` از HTTPS redirect با شاخه‌ی `UseWhen`.

- [ ] **Step 4: Run tests to verify they pass** — `dotnet test` → PASS (کل solution).

- [ ] **Step 5: Commit** — `feat(security): add headers, https, cors, rate limits, csrf and guard-rail tests (KAN-24)`

---

### Task B-09 (KAN-25): CI/CD

**Files:**
- Create: `.github/workflows/ci.yml`، `.github/workflows/deploy.yml`، `scripts/check-vulnerable.sh`، `docs/ci-self-hosted-runner.md`
- Test: `tests/Dokoon.RepoTests/WorkflowTests.cs`

**Interfaces:**
- Consumes: `scripts/verify-repo.sh` (B-01)، `scripts/fetch-contracts.sh` (B-07)، Dockerfile (B-05)، `RepoFiles` (B-05).
- Produces: jobهای `ci.yml` با این نام‌ها: `hygiene` (verify-repo.sh)، `build` (`dotnet format --verify-no-changes` + `dotnet build -c Release -warnaserror`)، `test` (همه‌ی پروژه‌های تست، Docker روی `ubuntu-latest`)، `contracts` (fetch با `secrets.CONTRACTS_READ_TOKEN` + ContractTests + گزارش `oasdiff breaking` به‌صورت artifact و `continue-on-error: true` تا وقتی endpointها کامل نشده‌اند — دلیلش در کامنت)، `secrets` (gitleaks روی کل تاریخچه، `fetch-depth: 0`)، `vulnerable-packages` (`scripts/check-vulnerable.sh`: خروجی `dotnet list package --vulnerable --include-transitive` اگر شامل `has the following vulnerable packages` بود → exit 1)، `image` (needs: build, test؛ build همیشه، push به `ghcr.io` فقط روی `main`). `deploy.yml`: `staging` روی push به `main` با `runs-on: [self-hosted, iran, staging]`؛ `production` با `workflow_dispatch` و `environment: production` (reviewer اجباری در تنظیمات GitHub).

- [ ] **Step 1: Write the failing test** — `tests/Dokoon.RepoTests/WorkflowTests.cs`

```csharp
using YamlDotNet.RepresentationModel;

namespace Dokoon.RepoTests;

public sealed class WorkflowTests
{
    private static YamlMappingNode Jobs(string file) => (YamlMappingNode)RepoFiles.Yaml($".github/workflows/{file}")["jobs"];
    private static IEnumerable<string> AllWorkflowTexts() =>
        Directory.GetFiles(Path.Combine(RepoFiles.Root, ".github/workflows"), "*.yml").Select(File.ReadAllText);

    [Fact]
    public void Ci_has_all_required_jobs()
        => Jobs("ci.yml").Children.Keys.Select(k => k.ToString())
            .ShouldBe(["hygiene", "build", "test", "contracts", "secrets", "vulnerable-packages", "image"], ignoreOrder: true);

    [Fact]
    public void Ci_runs_on_pull_requests_and_main()
    {
        var on = (YamlMappingNode)RepoFiles.Yaml(".github/workflows/ci.yml")["on"];
        on.Children.Keys.Select(k => k.ToString()).ShouldContain("pull_request");
        on.Children.Keys.Select(k => k.ToString()).ShouldContain("push");
    }

    [Fact]
    public void Secret_scan_checks_out_full_history()
        => RepoFiles.Read(".github/workflows/ci.yml").ShouldMatch(@"(?s)secrets:.*fetch-depth:\s*0");

    [Fact]
    public void Every_action_is_pinned_to_a_commit_sha()
    {
        foreach (var text in AllWorkflowTexts())
            foreach (var line in text.Split('\n').Where(l => l.TrimStart().StartsWith("uses:") || l.TrimStart().StartsWith("- uses:")))
                line.ShouldMatch(@"uses:\s*[\w.-]+/[\w./-]+@[0-9a-f]{40}", line);
    }

    [Fact]
    public void Workflows_default_to_read_only_token_and_avoid_pull_request_target()
    {
        foreach (var text in AllWorkflowTexts())
        {
            text.ShouldMatch(@"(?m)^permissions:\s*\n\s+contents:\s*read");
            text.ShouldNotContain("pull_request_target");
        }
    }

    [Fact]
    public void Production_deploy_is_gated_by_environment_and_runs_in_iran()
    {
        var jobs = Jobs("deploy.yml");
        var prod = (YamlMappingNode)jobs["production"];
        prod["environment"].ToString().ShouldBe("production");
        RepoFiles.Read(".github/workflows/deploy.yml").ShouldContain("workflow_dispatch");
        ((YamlSequenceNode)((YamlMappingNode)jobs["staging"])["runs-on"]).Select(n => n.ToString()).ShouldBe(["self-hosted", "iran", "staging"]);
    }

    [Fact]
    public void Image_is_pushed_only_from_main()
        => RepoFiles.Read(".github/workflows/ci.yml").ShouldMatch(@"push:\s*\$\{\{\s*github\.ref\s*==\s*'refs/heads/main'\s*\}\}");

    [Fact]
    public void Self_hosted_runner_is_documented()
        => File.Exists(Path.Combine(RepoFiles.Root, "docs/ci-self-hosted-runner.md")).ShouldBeTrue();
}
```

- [ ] **Step 2: Run test to verify it fails** — `dotnet test tests/Dokoon.RepoTests --filter "FullyQualifiedName~WorkflowTests"` → FAIL (فایل‌ها نیستند).

- [ ] **Step 3: Implement** — SHA هر action را از صفحه‌ی release همان action بردار و نسخه را در کامنت کنارش بنویس (`# v4.2.2`). gitleaks با `docker run zricethezav/gitleaks:<pinned> git --redact -v /repo` (نه gitleaks-action که برای org مجوز می‌خواهد). سند runner: نصب روی سرور ایرانی، labelهای `self-hosted, iran, staging|production`، کاربر غیر root، دسترسی فقط به docker، ریسک تحریم GitHub و برنامه‌ی جایگزین (mirror به Gitea).

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test tests/Dokoon.RepoTests` → PASS.
Run: `docker run --rm -v "$PWD:/repo" -w /repo rhysd/actionlint:latest -color` → بدون خطا.
Run: `bash scripts/check-vulnerable.sh` → exit 0.

- [ ] **Step 5: Commit** — `ci: add build, test, contract, secret-scan, package-scan and deploy workflows (KAN-25)`

> **کار مالک (خارج از کد):** مخزن GitHub بک‌اند هنوز remote ندارد. ساخت مخزن، push، فعال‌کردن branch protection روی `main`، تعریف environment `production` با reviewer، و secret `CONTRACTS_READ_TOKEN` (توکن فقط-خواندنی مخزن فرانت) با مالک است.

---

### Task B-10 (KAN-26): چارچوب k6

**Files:**
- Create: `perf/k6/lib/{config.js, thresholds.js, auth.js, checks.js}`، `perf/k6/smoke/health.js`، `perf/k6/selftest/lib.test.js`، `perf/k6/README.md`، `.github/workflows/perf.yml`
- Test: `perf/k6/selftest/lib.test.js`، `tests/Dokoon.RepoTests/PerfTests.cs`

**Interfaces:**
- Produces (k6 ES modules):
  - `config.js`: `export function baseUrl()` — `__ENV.BASE_URL` الزامی (نبود → `throw new Error('BASE_URL is required')`)، بدون `/` انتهایی.
  - `thresholds.js`: `export const READ_P95_MS = 200; export const WRITE_P95_MS = 400;` و `export function readThresholds(tag?)` / `writeThresholds(tag?)` → `{ 'http_req_duration{…}': ['p(95)<200'], http_req_failed: ['rate<0.01'], checks: ['rate>0.99'] }`.
  - `auth.js`: `export const AUDIENCES = { customer: { request: '/auth/otp/request', verify: '/auth/otp/verify' }, restaurant: { request: '/r/auth/otp/request', verify: '/r/auth/otp/verify' }, courier: { request: '/c/auth/otp', verify: '/c/auth/verify' } }` و `export function loginWithOtp(audience, phone)` → `{ accessToken, refreshToken }`؛ کد از `__ENV.OTP_DEV_CODE` (نبود → throw؛ هرگز پیش‌فرض ۱۲۳۴ در کد)؛ `export function authHeaders(session)`.
  - `checks.js`: `export function expectStatus(res, status, name)`.
  - هر endpoint آینده: `perf/k6/<module>/<endpoint>.js` با `options.thresholds = readThresholds()|writeThresholds()`.

- [ ] **Step 1: Write the failing tests**

`perf/k6/selftest/lib.test.js`
```javascript
import { check } from 'k6';
import { READ_P95_MS, WRITE_P95_MS, readThresholds, writeThresholds } from '../lib/thresholds.js';
import * as auth from '../lib/auth.js';
import * as config from '../lib/config.js';

const { AUDIENCES } = auth;

// Run WITHOUT -e BASE_URL / -e OTP_DEV_CODE so the fail-closed checks are exercised.
// Modules must not read __ENV at import time; only inside their functions.
export const options = { vus: 1, iterations: 1, thresholds: { checks: ['rate==1'] } };

function throws(fn) { try { fn(); return false; } catch (_) { return true; } }

export default function () {
  check(null, {
    'read p95 is 200ms': () => READ_P95_MS === 200,
    'write p95 is 400ms': () => WRITE_P95_MS === 400,
    'read thresholds use p95<200': () => JSON.stringify(readThresholds()).includes('p(95)<200'),
    'write thresholds use p95<400': () => JSON.stringify(writeThresholds()).includes('p(95)<400'),
    'error budget below 1%': () => readThresholds().http_req_failed[0] === 'rate<0.01',
    'customer otp path matches contract': () => AUDIENCES.customer.request === '/auth/otp/request',
    'restaurant otp path matches contract': () => AUDIENCES.restaurant.verify === '/r/auth/otp/verify',
    'courier otp path matches contract': () => AUDIENCES.courier.request === '/c/auth/otp' && AUDIENCES.courier.verify === '/c/auth/verify',
    'baseUrl fails closed without BASE_URL': () => __ENV.BASE_URL !== undefined || throws(() => config.baseUrl()),
    'login fails closed without OTP_DEV_CODE': () => __ENV.OTP_DEV_CODE !== undefined || throws(() => auth.loginWithOtp('customer', '09120000000')),
  });
}
```

`tests/Dokoon.RepoTests/PerfTests.cs`
```csharp
namespace Dokoon.RepoTests;

public sealed class PerfTests
{
    [Fact]
    public void Perf_workflow_runs_smoke_on_pull_requests_and_nightly_on_staging()
    {
        var text = RepoFiles.Read(".github/workflows/perf.yml");
        text.ShouldContain("pull_request");
        text.ShouldMatch(@"schedule:\s*\n\s*-\s*cron:");
        text.ShouldContain("perf/k6/smoke/health.js");
        text.ShouldContain("perf/k6/selftest/lib.test.js");
        text.ShouldMatch(@"runs-on:\s*\[\s*self-hosted\s*,\s*iran\s*,\s*staging\s*\]");
    }

    [Fact]
    public void Smoke_script_uses_shared_thresholds()
    {
        var text = RepoFiles.Read("perf/k6/smoke/health.js");
        text.ShouldContain("from '../lib/thresholds.js'");
        text.ShouldContain("from '../lib/config.js'");
        text.ShouldContain("/health/live");
    }

    [Fact]
    public void No_dev_otp_code_is_hard_coded()
        => Directory.GetFiles(Path.Combine(RepoFiles.Root, "perf/k6"), "*.js", SearchOption.AllDirectories)
            .Select(File.ReadAllText).ShouldAllBe(t => !t.Contains("'1234'") && !t.Contains("\"1234\""));
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `docker run --rm -v "$PWD/perf/k6:/k6" -w /k6 grafana/k6:<pinned> run selftest/lib.test.js` → FAIL (`../lib/thresholds.js` پیدا نمی‌شود).
Run: `dotnet test tests/Dokoon.RepoTests --filter "FullyQualifiedName~PerfTests"` → FAIL.

- [ ] **Step 3: Implement** طبق Interfaces. `perf.yml`: job `smoke` روی `pull_request` (compose بالا با `.env` ساخته‌شده از `.env.example` + مقادیر تصادفی CI، `--wait`، سپس selftest و smoke با `BASE_URL=http://localhost:8080`)؛ job `nightly` روی `schedule` (`cron: '30 22 * * *'` = ۰۲:۰۰ تهران) با `runs-on: [self-hosted, iran, staging]` و `BASE_URL` از `vars.STAGING_BASE_URL`؛ بودجه‌های rate-limit فقط در env همان staging بالا برده می‌شوند (قانون ۱۰). خروجی `--summary-export` به artifact.

- [ ] **Step 4: Run tests to verify they pass** — هر دو دستور Step 2 → PASS (selftest: `checks 100%`)؛ با compose بالا: `docker run --rm --network host -e BASE_URL=http://localhost:8080 -v "$PWD/perf/k6:/k6" -w /k6 grafana/k6:<pinned> run smoke/health.js` → thresholdها سبز.

- [ ] **Step 5: Commit** — `perf: add k6 framework, shared thresholds, otp auth helper and smoke workflow (KAN-26)`

---

## ترتیب اجرا و موازی‌کاری

| موج | تسک‌ها | شرط |
|---|---|---|
| ۱ | B-01 | — |
| ۲ | B-02 | مرج B-01 |
| ۳ | B-03، B-04، B-05 (موازی، فایل‌های جدا؛ فقط `Program.cs` مشترک است — B-03 اول مرج شود، بقیه rebase) | مرج B-02 |
| ۴ | B-06 (بعد از B-05)، B-07 و B-08 (بعد از B-03) | — |
| ۵ | B-09 | مرج B-04 و B-05 |
| ۶ | B-10 | مرج B-09 |

## نکته‌های اجرایی برای مدل کدنویس

- قبل از هر تسک: `git worktree add .worktrees/KAN-<n> -b feature/KAN-<n>-<name> main`.
- تست‌های این سند **عین متن** کپی شوند. اگر تستی به خاطر تفاوت API واقعی یک کتابخانه کامپایل نشد (مثلاً امضای delegate در Mediator، نام property در Npgsql extension)، فقط همان فراخوانی را با API واقعی تطبیق بده؛ مقدار assertionها و نام تست‌ها عوض نمی‌شود، و تغییر را در توضیح PR بنویس.
- تست‌های `Dokoon.Api.Tests` هرگز نباید به Docker یا `.env` محلی وابسته شوند (CI `.env` ندارد).
- هر جا این سند تصمیمی نگرفته (چیدمان داخلی کلاس، نام متد خصوصی)، انتخاب معقول خودت را بکن؛ هر جا با spec در تضاد دیدی، کد ننویس و از مالک بپرس.
