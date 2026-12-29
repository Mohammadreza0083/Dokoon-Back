<div align="center">

# 🛵 Dokoon Backend

**One server for the Loghme Chi (Dokoon) apps: customer · restaurant · courier · fleet · admin**

[![.NET 10](https://img.shields.io/badge/.NET-10_LTS-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![PostgreSQL](https://img.shields.io/badge/PostgreSQL-17_+_PostGIS-4169E1?logo=postgresql&logoColor=white)](https://postgis.net/)
[![Redis](https://img.shields.io/badge/Redis-7.4-DC382D?logo=redis&logoColor=white)](https://redis.io/)
[![Docker](https://img.shields.io/badge/Docker-chiseled_non--root-2496ED?logo=docker&logoColor=white)](deploy/docker-compose.yml)
[![Architecture](https://img.shields.io/badge/architecture-Modular_Monolith-0E8A16)](#architecture)
[![Warnings](https://img.shields.io/badge/build_warnings-0-brightgreen)](Directory.Build.props)

[Quick start](#quick-start) • [Architecture](#architecture) • [Modules](#modules) • [Configuration](#configuration) •
[Tests](#tests) • [Docker](#run-with-docker) • [Security](#security) • [CI/CD](#git-and-cicd) • [Status](#status)

</div>

---

> [!NOTE]
> The frontends are built against **OpenAPI contracts**, and this server implements them.
> Coding rules (for people and models): [`CLAUDE.md`](CLAUDE.md) · Design: [spec](docs/superpowers/specs/2026-11-27-dokoon-backend-design.md) ·
> Tasks: [TASKS-BACKEND](docs/TASKS-BACKEND.md) · Owner decisions: [decisions](docs/decisions.md). Except for this file, most documents are in Persian.

## Quick start

Requirements: **.NET SDK 10.0.403** (pinned in `global.json`), **Docker**, and **Git Bash** on Windows for the scripts.

```bash
bash scripts/setup-dev.sh        # once: installs the pre-push hook (gitleaks)
bash scripts/fetch-contracts.sh  # downloads the OpenAPI contracts from the pinned frontend commit
dotnet build Dokoon.slnx         # every warning is an error
dotnet test --solution Dokoon.slnx
bash scripts/verify-repo.sh      # repository hygiene
```

To run the API outside Docker, set the variables of [`.env.example`](.env.example) in your shell or IDE and run
`dotnet run --project src/Bootstrapper/Dokoon.Api`. Settings are validated at startup: the app does not start
when a required value is missing or invalid.

| Address | Purpose |
|---|---|
| `/v1/...` | All contract routes, for example `POST /v1/auth/otp/request` |
| `/health/live` · `/health/ready` | Health probes; ready also checks the dependencies |
| `/scalar` | Interactive API docs: open in Development, admin only elsewhere |

## Architecture

```mermaid
flowchart LR
    C([Customer / restaurant / courier / fleet / admin]) -->|HTTPS| E
    subgraph Module [Every module]
        direction LR
        E[Thin endpoint] -->|ISender.Send| P
        subgraph P [Mediator pipeline]
            direction LR
            L[Logging] --> V[Validation] --> T[Transaction] --> H[Handler]
        end
        H --> D[Domain]
        H --> I[Infrastructure]
    end
    I --> PG[(PostgreSQL<br/>one schema per module)]
    I --> R[(Redis)]
    I -.Outbox.-> OM[Other modules<br/>via Contracts]
```

| Rule | Meaning |
|---|---|
| **Thin endpoints** | Bind the DTO, send one command or query, map the `Result` to HTTP. No logic, data access or validation. |
| **CQRS** | Each use case is a command or query with a handler and a validator, using the MIT-licensed `Mediator` package. |
| **Module boundaries** | Modules reference only each other's `*.Contracts`. Separate schema and `DbContext`; no foreign keys across schemas. |
| **Layers** | Domain has no framework dependency; Application does not depend on Infrastructure, Web or EF Core. |
| **Errors** | Business errors are `Result`/`Error`, returned as ProblemDetails with `code`, `message`, `details` and `traceId`. |

Architecture tests enforce these rules.

```text
src/
  Bootstrapper/Dokoon.Api/   host, middleware order, health checks
  BuildingBlocks/            shared kernel, pipeline, outbox/inbox, idempotency, web security
  Modules/<Name>/            Domain · Application · Infrastructure · Endpoints · Contracts
tests/                       unit · architecture · HTTP · integration · contract · repository
tools/Dokoon.FieldCrypto/    encrypts and decrypts protected fields outside the database
templates/dokoon-module/     dotnet new template for a module
contracts/contracts.lock     pinned frontend contracts
deploy/                      compose files, database roles, Loki, Grafana
perf/k6/                     performance scripts
docs/                        design, tasks, plans, runbooks, contract notes
```

## Modules

| Module | Responsibility |
|---|---|
| Identity | OTP and admin sign-in, sessions, admin accounts and roles, audit log |
| Geo · Content · Media | Cities and maps, app pages and configuration, file uploads |
| Customers · Catalog | Profiles and addresses; restaurants, menus, search and home |
| Onboarding | Restaurant, courier and fleet registration, documents and bank accounts |
| Ordering · Dispatch · Payments | Checkout and order lifecycle; courier offers and delivery; gateways and refunds |
| Promotions · Reviews · Notifications | Discounts and invites; ratings; SMS and push |
| Finance · Support | Commission, settlements, payouts and debt; tickets and FAQ |

To add a module:

```bash
dotnet new install ./templates/dokoon-module
dotnet new dokoon-module -n Example -o src/Modules/Example
```

Add its projects to `Dokoon.slnx`, register the module in `Program.cs`, and reference it from `tests/Dokoon.ArchitectureTests`.

## Configuration

All secrets come from environment variables. `.env.example` lists the names; copy it to `.env`, which is never committed.

| Variables | Notes |
|---|---|
| `Database__*`, `Redis__*`, `Storage__*` | Data stores. The app uses a limited database role; migrations use the owner role. |
| `Identity__*` | SMS provider, OTP and token hash key. |
| `Admin__BootstrapPhone`, `Admin__BootstrapPassword` | Creates the first admin while no admin exists. It becomes a super admin and can open the panel without `AdminPanel__Assignments`. `Admin__BootstrapName` and `Admin__BootstrapEmail` are optional. |
| `Onboarding__FieldEncryption__*` | Keys for bank account numbers and national IDs. **Production does not start without them, and losing a key loses the data it protects.** See the [runbook](docs/runbooks/field-encryption.md). |
| `Payments__*` | Gateway merchant IDs and allowed return URLs. |
| `Finance__*` | Initial finance values and the two-person payout approval threshold. |
| `Notifications__*`, `Maps__*` | Push and map providers. |

Until an admin saves other rates in the panel, the restaurant commission is 12% of the items and the courier
commission is 12% of the delivery fee. A fleet can have its own rate.

### Courier sessions

Browsers send `X-Loghmechi-Client: courier-web` and receive HttpOnly cookies. The Android app sends
`X-Loghmechi-Client: courier-android` and receives `accessToken`, `refreshToken` and `expiresInSec` in the body, without
cookies. It sends the access token as `Authorization: Bearer ...` and renews it with `POST /v1/c/auth/refresh`.

## Tests

```bash
dotnet test --solution Dokoon.slnx                     # everything; integration tests need Docker
dotnet test --project tests/Dokoon.ArchitectureTests   # one project
bash scripts/pre-pr.sh                                 # the CI checks, before opening or updating a PR
```

Work is test-first. Integration tests use real PostgreSQL through Testcontainers, and contract tests check responses
against the pinned OpenAPI files. A task is done when its domain, handler, integration and contract tests pass, the
build has no warnings and CI is green.

The frontend repository owns the contracts. `contracts/contracts.lock` pins the exact commits; to change a contract,
change it there and then raise the `ref` here. Backend additions and notes for the frontend are in [`docs/contracts`](docs/contracts).

## Run with Docker

```bash
cp .env.example .env    # replace every CHANGE_ME
docker compose --env-file .env -f deploy/docker-compose.yml up -d --build --wait
```

| Service | Role | Host address |
|---|---|---|
| `api` | Chiseled, non-root image | `127.0.0.1:8080` |
| `postgis` · `redis` · `storage` | Database, cache, S3-compatible files | not published |
| `loki` · `grafana` | Logs and dashboards | `127.0.0.1:3000` |

> [!WARNING]
> The app does **not** run migrations at startup. Run them as a separate step with the owner role:

```bash
docker build --target migrations -t dokoon-migrations .
docker run --rm --network dokoon_default -e Database__MigrationConnectionString dokoon-migrations
```

After the migrations, `bash scripts/seed-dev.sh` loads sample data into a local Development stack.

## Security

- Deny by default: every endpoint needs authorization unless it is on the reviewed anonymous list.
- Opaque tokens, stored as hashes, so sessions can be revoked at once. CSRF protection for cookie sessions.
- Bank account numbers and national IDs are encrypted with AES-256-GCM.
- Rate limits, security headers, a CORS allow-list and idempotency keys on sensitive writes.
- No secrets in code, images or logs. Phone numbers and other sensitive data are masked in logs.
- CI runs gitleaks and a scan for vulnerable packages.

## Git and CI/CD

- One task = one `feature/KAN-<n>-<short-name>` branch in a worktree under `.worktrees/`, and one PR.
- Conventional Commits with the Jira key: `feat(identity): add otp challenge (KAN-27)`.
- `ci.yml` builds, tests and scans. `deploy.yml` deploys staging after a green `main`, and production with manual
  approval; both need a [self-hosted runner](docs/ci-self-hosted-runner.md). `perf.yml` runs the k6 scripts.

## Status

| Epic | Scope | State |
|:-:|---|---|
| E0–E2 | Foundation, identity, geo, content and media | Implemented |
| E3–E5 | Customers, catalog, onboarding | Implemented |
| E6–E8 | Ordering, dispatch, payments | Implemented |
| E9–E10 | Promotions, reviews, notifications, finance, support | Implemented |
| E11 | Admin API | Implemented; frontend integration in progress |
| E12 | Release preparation | Not finished |

Not available yet: online payment of a restaurant's debt (`POST /r/debt/payment`) and handing an order from the
restaurant's courier to a Dokoon courier (`/r/orders/{id}/loghmechi-courier`).
