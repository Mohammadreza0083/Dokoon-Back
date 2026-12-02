<div align="center">

# 🛵 Dokoon Backend

**سرور واحدِ اپ‌های دکون — مشتری · رستوران · پیک · ادمین**

[![.NET 10](https://img.shields.io/badge/.NET-10_LTS-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![PostgreSQL](https://img.shields.io/badge/PostgreSQL-17_+_PostGIS-4169E1?logo=postgresql&logoColor=white)](https://postgis.net/)
[![Redis](https://img.shields.io/badge/Redis-7.4-DC382D?logo=redis&logoColor=white)](https://redis.io/)
[![Docker](https://img.shields.io/badge/Docker-chiseled_non--root-2496ED?logo=docker&logoColor=white)](deploy/docker-compose.yml)
[![Grafana](https://img.shields.io/badge/Logs-Serilog_→_Loki_→_Grafana-F46800?logo=grafana&logoColor=white)](deploy/grafana)
[![k6](https://img.shields.io/badge/Perf-k6-7D64FF?logo=k6&logoColor=white)](perf/k6)
<br/>
[![Architecture](https://img.shields.io/badge/architecture-Modular_Monolith_+_DDD-0E8A16)](#-معماری)
[![CQRS](https://img.shields.io/badge/CQRS-Mediator_(MIT)-0E8A16)](#-معماری)
[![TDD](https://img.shields.io/badge/workflow-TDD-0E8A16)](#-تستها)
[![Tests](https://img.shields.io/badge/tests-275_passing-brightgreen)](#-تستها)
[![Warnings](https://img.shields.io/badge/build_warnings-0-brightgreen)](Directory.Build.props)

[شروع سریع](#-شروع-سریع) •
[معماری](#-معماری) •
[ساختار](#-ساختار-مخزن) •
[تست‌ها](#-تستها) •
[Docker](#-اجرا-با-docker) •
[امنیت](#-امنیت) •
[نقشه‌ی راه](#-نقشهی-راه)

</div>

---

> [!NOTE]
> فرانتند هر سه اپ از قبل روی **قرارداد OpenAPI** ساخته شده. این سرور همان قرارداد را دقیق پیاده می‌کند تا فرانت بدون تغییر از mock به سرور واقعی برود.
> قوانین کدنویسی (برای انسان و مدل): **[`CLAUDE.md`](CLAUDE.md)** · طراحی: **[spec](docs/superpowers/specs/2026-11-27-dokoon-backend-design.md)** · تسک‌ها: **[TASKS-BACKEND](docs/TASKS-BACKEND.md)**

## ⚡ شروع سریع

> [!IMPORTANT]
> پیش‌نیاز: **.NET SDK 10.0.403** (قفل در `global.json`) · **Docker** · روی ویندوز **Git Bash** برای اسکریپت‌ها.

```bash
bash scripts/setup-dev.sh        # یک بار: hook پیش از push (gitleaks، با fallback داکر)
bash scripts/fetch-contracts.sh  # دریافت قراردادهای OpenAPI از commit قفل‌شده‌ی فرانت
dotnet build Dokoon.slnx         # هر هشدار = خطا
dotnet test --solution Dokoon.slnx
bash scripts/verify-repo.sh      # بهداشت مخزن: ignoreها، تنظیمات، نبودِ حرف فارسی در کد
```

| آدرس | چیست |
|---|---|
| `/v1/...` | همه‌ی مسیرهای قرارداد (مثلاً `POST /v1/auth/otp/request`) |
| `/health/live` · `/health/ready` | پروب‌های سلامت (ready، DB/Redis/Storage را می‌سنجد) |
| `/scalar` | مستندات تعاملی — در Development باز، در بقیه فقط برای ادمین |

<details>
<summary><b>اجرای API بدون Docker برای خودِ اپ</b></summary>

```bash
cp .env.example .env     # همه‌ی CHANGE_MEها را پر کنید — این فایل هرگز کامیت نمی‌شود
dotnet run --project src/Bootstrapper/Dokoon.Api
```

تنظیمات در شروع اعتبارسنجی می‌شوند؛ اگر چیزی کم یا نامعتبر باشد اپ **بالا نمی‌آید** (fail-closed).
</details>

## 🧭 معماری

```mermaid
flowchart LR
    C([اپ مشتری / رستوران / پیک / ادمین]) -->|HTTPS| E

    subgraph Module [هر ماژول]
        direction LR
        E[Endpoint<br/><i>لاغر</i>] -->|ISender.Send| P
        subgraph P [Mediator pipeline]
            direction LR
            L[Logging] --> V[Validation] --> T[Transaction] --> H[Handler]
        end
        H --> D[(Domain<br/>aggregate · invariant · event)]
        H --> I[Infrastructure<br/>EF Core · Redis · Providers]
    end

    I --> PG[(PostgreSQL<br/>schema per module)]
    I --> R[(Redis)]
    I -.Outbox.-> OM[ماژول‌های دیگر<br/>via Contracts]
```

<table>
<tr><th>اصل</th><th>معنی</th><th>چه کسی اجبار می‌کند</th></tr>
<tr><td>🪶 <b>Endpoint لاغر</b></td><td>bind کردن DTO ← یک command/query ← نگاشت <code>Result</code> به HTTP. بدون منطق، DB یا validator.</td><td>تست معماری</td></tr>
<tr><td>📨 <b>CQRS</b></td><td>هر use case = <code>Command/Query</code> + <code>Handler</code> + <code>Validator</code> با کتابخانه‌ی <code>Mediator</code> (MIT؛ MediatR پولی است)</td><td>تست guard-rail</td></tr>
<tr><td>🧱 <b>مرز ماژول</b></td><td>ارجاع فقط به <code>*.Contracts</code>؛ schema و DbContext جدا؛ بدون FK بین schemaها</td><td>تست معماری</td></tr>
<tr><td>🧅 <b>لایه‌ها</b></td><td>Domain بدون فریم‌ورک؛ Application بدون Infrastructure/Web</td><td>تست معماری</td></tr>
<tr><td>🚦 <b>خطا</b></td><td><code>Result&lt;T&gt;</code> نه exception؛ پاسخ: ProblemDetails با <code>code</code>، <code>message</code>، <code>details</code>، <code>traceId</code></td><td>تست HTTP + قرارداد</td></tr>
</table>

<details>
<summary><b>چرخه‌ی یک درخواست، قدم به قدم</b></summary>

```mermaid
sequenceDiagram
    autonumber
    participant App as کلاینت
    participant MW as Middlewareها
    participant EP as Endpoint
    participant M as Mediator
    participant H as Handler
    participant DB as Postgres
    App->>MW: POST /v1/...
    MW->>MW: ForwardedHeaders · CorrelationId · SecurityHeaders · RateLimit · Auth
    MW->>EP: درخواست مجاز
    EP->>M: Send(command)
    M->>M: Logging → Validation (422)
    M->>H: Transaction
    H->>DB: تغییرات + Outbox (یک تراکنش)
    H-->>EP: Result<T>
    EP-->>App: 200 یا ProblemDetails {code, message}
```
</details>

## 🗂 ساختار مخزن

```text
backend/
├─ src/
│  ├─ Bootstrapper/Dokoon.Api/            host، ترتیب امنیتی middlewareها، health
│  ├─ BuildingBlocks/
│  │  ├─ Dokoon.SharedKernel/             Entity · AggregateRoot · Result/Error · Money · PhoneNumber
│  │  ├─ ….Application/                   رفتارهای pipeline · cursor paging
│  │  ├─ ….Infrastructure/                قراردادهای EF · Outbox/Inbox · Idempotency · UnitOfWork
│  │  └─ ….Web/                           IModule · نگاشت خطا · امنیت · OpenAPI · لاگ
│  └─ Modules/<Name>/                     Domain · Application · Infrastructure · Endpoints · Contracts
├─ tests/                                 واحد · معماری · HTTP · یکپارچه · قرارداد · مخزن
├─ templates/dokoon-module/               قالب dotnet new برای ماژول جدید
├─ contracts/contracts.lock               commit قفل‌شده‌ی قراردادهای فرانت
├─ deploy/                                compose · roleهای DB · Loki · داشبورد Grafana
├─ perf/k6/                               تست کارایی هر endpoint
└─ docs/                                  طراحی · تسک‌ها · طرح اجرایی هر Epic
```

<details>
<summary><b>➕ افزودن ماژول یا use case جدید</b></summary>

```bash
dotnet new install ./templates/dokoon-module
dotnet new dokoon-module -n Identity -o src/Modules/Identity
```

1. پروژه‌ها را به `Dokoon.slnx` و ماژول را به آرایه‌ی `modules` در `Program.cs` اضافه کنید.
2. پروژه‌های ماژول را به `tests/Dokoon.ArchitectureTests` ارجاع دهید تا قواعد روی آن هم اجرا شود.
3. هر use case یک پوشه: `XCommand` · `XCommandHandler` · `XCommandValidator`.
4. endpoint فقط `sender.Send(...)` و `ToHttpResult(...)`؛ با policy، rate-limit، `Produces` و XML summary صریح.
5. **اول تست قرمز**، بعد کد؛ اسکریپت k6 در `perf/k6/<module>/<endpoint>.js`.
</details>

## 🧪 تست‌ها

| پروژه | پوشش | 🐳 |
|---|---|:-:|
| `SharedKernel.Tests` | value objectها، Result | |
| `BuildingBlocks.Application.Tests` | رفتارهای pipeline، cursor | |
| `BuildingBlocks.Web.Tests` | نگاشت خطا، ماسک داده‌ی حساس | |
| `Api.Tests` | HTTP واقعی: امنیت، health، خطا، OpenAPI | |
| `ArchitectureTests` | مرز ماژول، endpoint لاغر، validator | |
| `BuildingBlocks.Infrastructure.IntegrationTests` | Postgres واقعی: Outbox، Idempotency، roleها | ✅ |
| `ContractTests` | پاسخ‌ها در برابر YAMLهای قرارداد | |
| `RepoTests` | Dockerfile، compose، workflowها | |

```bash
dotnet test --solution Dokoon.slnx                     # همه
dotnet test --project tests/Dokoon.ArchitectureTests   # یکی
```

> [!TIP]
> **Definition of Done** هر تسک: تست قبل از کد · تست دامنه + handler + یکپارچه · تست قرارداد · اسکریپت k6 با آستانه‌ی p95 · مستند Scalar کامل · build بدون هشدار · CI سبز.

## 📜 قرارداد API

مخزن فرانت **منبع حقیقت** است. `contracts/contracts.lock` مخزن و commit دقیق را نگه می‌دارد؛ `fetch-contracts.sh` فایل‌های `customer` / `restaurant` / `courier` را می‌گیرد و CI خروجی OpenAPI کد را با **oasdiff** در برابرشان می‌سنجد. تغییر رفتار = PR روی قرارداد در مخزن فرانت + بالا بردن `ref`.

## 🐳 اجرا با Docker

```bash
cp .env.example .env
docker compose -f deploy/docker-compose.yml --env-file .env up -d --build
```

| سرویس | نقش | پورت میزبان |
|---|---|---|
| `api` | ایمیج chiseled، کاربر غیر root | `127.0.0.1:8080` |
| `postgis` | PostgreSQL 17 + PostGIS، roleهای مالک و اپ | — |
| `redis` | کش نشست، backplane | — |
| `storage` | SeaweedFS (S3-سازگار) | — |
| `loki` · `grafana` | لاگ و داشبورد | `127.0.0.1:3000` |

> [!WARNING]
> migration هنگام بالا آمدن اپ اجرا **نمی‌شود**. مرحله‌ای جداست با role مالک: `docker build --target migrations` و اجرا با `Database__MigrationConnectionString`. خود اپ با role محدود (فقط DML) وصل می‌شود.

## 🔐 امنیت

- 🔑 هیچ راز در کد، ایمیج یا لاگ — فقط env؛ `.env*` و کلیدها (`*.pem`، `*.key`، `*.pfx`) در هر دو ignore.
- 🕵️ gitleaks در pre-push و روی کل تاریخچه در CI؛ اسکن پکیج‌های آسیب‌پذیر.
- 🚪 deny-by-default: هر endpoint بدون `AllowAnonymous` احراز هویت می‌خواهد.
- 🛡 HTTPS + HSTS · CSP و هدرهای امنیتی · CORS با allow-list · rate-limit سراسری و نام‌دار · CSRF برای کوکی.
- 🎭 ماسک موبایل و داده‌ی حساس در لاگ؛ `X-Correlation-Id` روی هر درخواست.
- 🎟 توکن **مات** (نه JWT) برای ابطال فوری نشست‌ها.

## 🔀 Git و CI/CD

```mermaid
gitGraph
    commit id: "spec + tasks"
    branch feature/KAN-17
    commit id: "B-01 hygiene"
    branch feature/KAN-18
    commit id: "B-02 skeleton"
    commit id: "B-03 … B-10"
    branch feature/KAN-27-otp
    commit id: "E1: B-11 OTP"
```

- هر تسک: برانچ `feature/KAN-<n>-<short-name>` در worktree جدا زیر `.worktrees/` + یک PR.
- Conventional Commits با کلید Jira: `feat(identity): add otp challenge (KAN-27)`.
- `ci.yml` بهداشت · build · تست · قرارداد · gitleaks · اسکن پکیج · ایمیج — `deploy.yml` staging خودکار، production با تأیید ([runner داخل ایران](docs/ci-self-hosted-runner.md)) — `perf.yml` smoke در PR و اجرای شبانه.

## 🗺 نقشه‌ی راه

| | Epic | وضعیت |
|:-:|---|---|
| ✅ | **E0** پایه (KAN-4 · B-01..B-10) | کامل و تست‌شده — در برانچ‌ها، منتظر مرج به `main` |
| 🟡 | **E1** هویت و دسترسی (KAN-5 · B-11..B-15) | B-11 (OTP) و B-12 (نشست مات) پیاده‌سازی شد؛ B-13 تا B-15 طبق [طرح اجرایی](docs/superpowers/plans/2026-12-01-e1-identity.md) |
| ⏳ | E2 جغرافیا/محتوا/رسانه · E3 مشتری | پس از B-13 |
| ⏳ | E4 کاتالوگ · E5 ثبت‌نام و ناوگان | پس از E2 |
| ⏳ | E6 سفارش · E7 پیک · E8 پرداخت | |
| ⏳ | E9 تخفیف/نظر/اعلان · E10 مالی · E11 ادمین · E12 انتشار | |

<div align="center">
<sub>کد، کامنت و پیام کامیت انگلیسی · سندها فارسی · ساخته‌شده با TDD</sub>
</div>
