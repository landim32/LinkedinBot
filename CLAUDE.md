# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Build & Run

```bash
dotnet build                                    # Build all projects
dotnet run --project LinkedinBot.Console        # Run interactive console
dotnet run --project LinkedinBot.Worker         # Run headless worker
dotnet run --project LinkedinBot.Api            # Run SaaS HTTP API (see "SaaS" below)
dotnet run --project LinkedinBot.CloudWorker    # Run SaaS cloud bot queue (Hangfire)
docker compose up --build                       # Run Worker + Postgres in Docker
docker compose --profile console up linkedinbot --build  # Run Console in Docker
docker compose --profile api up --build         # Run SaaS API + CloudWorker (+ Postgres + Worker) in Docker
```

**Playwright install (Windows):**
```bash
powershell -Command "playwright install chromium"
```

**EF Core migrations:**
```bash
# Postgres
dotnet ef migrations add <Name> --project LinkedinBot.Infra.Postgres --startup-project LinkedinBot.Console --context JobHistoryDbContext --output-dir Data/Migrations
# Sqlite
dotnet ef migrations add <Name> --project LinkedinBot.Infra.Sqlite --startup-project LinkedinBot.Console --context SqliteJobHistoryDbContext --output-dir Data/Migrations
```

There are no tests in this project.

## Architecture

Clean Architecture with 10 projects. Dependency flow: Console/Worker → Application → [Infra + Infra.Json + Infra.Postgres + Infra.Sqlite] → Infra.Interfaces → Domain → DTO.

| Project | Role | Key Files |
|---------|------|-----------|
| **DTO** | POCOs, settings classes, no dependencies | `Models/AppSettings.cs`, `Models/JobListing.cs`, `Models/CompatibilityResult.cs` |
| **Domain** | Business logic + service interfaces | `Services/JobAnalyzerService.cs` (60% confidence threshold), `Services/Interfaces/IChatGptService.cs` |
| **Infra.Interfaces** | Infrastructure contracts, uses `IPage` from Playwright | `AppServices/IBrowserAppService.cs`, `IJobHistoryAppService.cs`, `ILinkedIn*AppService.cs` |
| **Infra** | Playwright + OpenAI AppServices | `AppServices/` (Browser, Auth, Search, Apply, ChatGpt), `Constants/Selectors.cs` |
| **Infra.Json** | JSON file-based job history | `Repositories/JsonJobHistoryRepository.cs` |
| **Infra.Postgres** | Postgres job history (EF Core + Npgsql) | `Repositories/PostgresJobHistoryRepository.cs`, `Data/JobHistoryDbContext.cs` |
| **Infra.Sqlite** | SQLite job history (EF Core) | `Repositories/SqliteJobHistoryRepository.cs`, `Data/SqliteJobHistoryDbContext.cs` |
| **Application** | DI wiring only | `Initializer.cs` — `RegisterServices()` extension method |
| **Console** | Interactive entry point with Ctrl+C handling | `Program.cs` — orchestration loop with interactive pause |
| **Worker** | BackgroundService for Docker/headless | `Program.cs`, `LinkedInBotWorker.cs` — scoped DbContext per cycle |

### Key Design Decisions

- **`IChatGptService` lives in Domain** (not Infra.Interfaces) because `JobAnalyzerService` depends on it — Dependency Inversion Principle.
- **`IPage` (Playwright) exposed in Infra.Interfaces** — pragmatic choice since Console/Worker orchestrate browser interaction directly.
- **Console/Worker never reference Infra projects directly** — only Infra.Interfaces for type definitions.
- **Infra.Interfaces depends only on DTO** — no dependency on Domain or Infra.
- **Four Infra projects**: `Infra` (browser/AI AppServices), `Infra.Json` (file persistence), `Infra.Postgres` (Postgres persistence), `Infra.Sqlite` (SQLite persistence).
- **Job history provider is config-selectable** via `DataConnection:Provider`: `sqlite` (default) | `postgres` | `json`.
- **All persistence config in one section** (`DataConnection`): `Provider`, `ConnectionString`, `FilePath`.
- **`InteractivePrompt` config** controls unrecognized form behavior: `true` (Console) pauses for user input, `false` (Worker) skips.
- **Selectors centralized** in `Infra/Constants/Selectors.cs` — update here when LinkedIn changes DOM.

### DI Lifetimes

- **Singleton:** `ChatGptService`, `BrowserService`, `JsonJobHistoryRepository`
- **Transient:** LinkedIn services (`Auth`, `Search`, `Apply`), `JobAnalyzerService`
- **Scoped:** `PostgresJobHistoryRepository`, `SqliteJobHistoryRepository` (per-scope DbContext)

## Configuration

All settings use `IOptions<T>` pattern. Section names: `LinkedIn`, `OpenAI`, `JobSearch`, `Browser`, `DataConnection`, `Resume`. All persistence-related settings are consolidated under `DataConnection`:

```json
"DataConnection": {
  "Provider": "sqlite",              // sqlite | postgres | json
  "FilePath": "",                     // used by json provider only
  "ConnectionString": "Data Source=job-history.db"  // used by sqlite/postgres providers
}
```

Sensitive files (`appsettings.json`, `resume.md`) are gitignored — only `.example` variants are tracked.

## Conventions

- Async methods suffixed with `Async`
- Private readonly fields prefixed with `_`
- All LinkedIn DOM selectors go in `Selectors.cs` (pt-BR localized button text)
- Structured logging with Serilog: `Information` for user-visible actions, `Debug` for details, `Warning` for recoverable errors
- Use the `/dotnet-architecture` skill when creating new entities, services, or repositories — it covers all layers in order

### Skills (mandatory)

The skills in `.claude/skills/` (from the awesome-ai-skills repository) are the project standard. Read the matching `SKILL.md` before implementing and follow it:

| Skill | Use for |
|---|---|
| `dotnet-architecture` | Layers: DTO → Infra.Interfaces → Domain → Infra → Application |
| `dotnet-auth` | JWT authentication |
| `dotnet-fluent-validation` | Input validation of DTOs |
| `dotnet-test` | Unit tests (`LinkedinBot.Tests`, xUnit + Moq) |
| `dotnet-test-api` | External API tests (`LinkedinBot.ApiTests`, xUnit + Flurl + FluentAssertions) |
| `dotnet-env` | Environments (Development / Docker / Production), `.env` secrets |
| `dotnet-s3` | File storage in S3-compatible buckets |
| `dotnet-mailersend` | E-mail via MailerSend |
| `dotnet-multi-tenant` | Database-per-tenant (B2B) multi-tenancy |
| `dotnet-doc-controller` | API documentation per controller |
| `dotnet-graphql`, `dotnet-asaas` | GraphQL / Asaas payments, when needed |
| `doc-manager`, `readme-generator`, `mermaid-chart` | Documentation |

When a skill conflicts with an explicit issue requirement or with the rule of keeping the local bot (Console/Worker and their projects) unchanged, follow the requirement and document the divergence.

## Docker

Single parametrized `Dockerfile` with `ARG PROJECT` (defaults to Console). `docker-compose.yml` services: `postgres` (16-alpine), `worker` (auto-migrates on startup), `linkedinbot` (console, optional profile). Worker overrides: `DataConnection__Provider=postgres`, `DataConnection__ConnectionString=...`, `Browser__Headless=true`, `Browser__Channel=chromium`.

## SaaS (LinkedinBot.Api) — additive layer

The SaaS is built **on top of** the local bot without changing it: Console/Worker, their `Initializer.RegisterServices()`, the `Infra.Json/Postgres/Sqlite` projects, their database and migrations stay as in the original bot. SaaS code goes in new projects/files only.

| Project / file | Role |
|---|---|
| **Api** | ASP.NET Core host. `Program.cs` — `RegisterServices()` + `RegisterSaas()`; `Extensions/ApiSetup.cs` — Data Protection, JWT bearer + scope policies, rate limiting, controllers + Swagger. `Controllers/` — thin controllers over the domain services (`AuthController`, `SearchPreferencesController`, `ResumeController`, `LinkedInSessionController`, `BotController`, `JobsController`, `VersionController`), all deriving from `LinkedinBotControllerBase` (`Execute` maps `AppException` → HTTP status + `{ message }`). `Auth/` — `AuthPolicies`, `RateLimitPolicies`, `HttpContextUserAccessor` |
| **Domain.Saas** | SaaS business rules (the original `Domain` stays unchanged): `Services/` (`AuthService`, `SearchPreferenceService`, `ResumeService`, `LinkedInSessionService`, `BotService`, `BotDispatchService`, `BotRunService`, `JobService`, `JobTrackingService`, `JobStatusFlow`) with interfaces in `Services/Interfaces/`; `Validators/SearchPreferenceValidator` |
| **CloudWorker** | Cloud bot host (Hangfire): `Jobs/DispatchDueSearchesJob` (recurring, every minute), `Jobs/BotRunJob` (one run, per-user distributed lock), `AppServices/` (`HangfireBotJobQueueAppService`, `JobUserContext`), `Extensions/CloudWorkerSetup.cs` (storage, retry/dead-letter filter, server) |
| **Infra.Saas** | SaaS database: `Data/SaasDbContext.cs` (Identity + multi-tenant), `Repositories/` (`SaasJobHistoryRepository`, `SaasRefreshTokenRepository`, `SaasSearchPreferenceRepository`, `SaasResumeRepository`, `SaasUserJobRepository`, `SaasBotStateRepository`, `SaasBotRunRepository`, `SaasBotQueueStoreRepository`), `AppServices/` (`SmtpEmailAppService`, `LocalFileStorageAppService`, `PdfResumeTextAppService`, `LinkedInSessionVault`, `JwtTokenAppService`, `IdentityUserAccountAppService`, `PlaywrightBrowserPoolAppService`, `CloudBotRunAppService`, `SaasChatGptAppService`). References `Infra`/`Domain` (original, unchanged) to reuse the LinkedIn services and `Domain.Saas` |
| **Application/SaasInitializer.cs** | `RegisterSaas()` — SaaS DI wiring (separate from `Initializer.cs`); `AddSaasKeyEncryption()` — Data Protection key certificate (Api + CloudWorker); `RegisterCloudBot()` — CloudWorker-only services |
| **DTO** | SaaS-only models: `User` (`IdentityUser<Guid>`), `RefreshToken`, `SearchPreference`, `UserResume`, `LinkedInSession`, `UserJob`/`JobStatus`/`JobStatusTransition`, `BotState`, `BotRun`, `AuthScopes`, `SaasSettings.cs`, `BotQueueSettings`, `CloudBrowserSettings`; request/response DTOs in `Auth/`, `SearchPreferences/`, `Resumes/`, `LinkedInSessions/`, `Bot/`, `Jobs/`; business exceptions in `Exceptions/AppExceptions.cs` |
| **Infra.Interfaces** | SaaS contracts: `ICurrentUserAccessor`, `IUserAccountAppService`, `IJwtTokenAppService`, `IRefreshTokenAppService`, `IEmailAppService`, `ISearchPreferenceAppService`, `IResumeAppService`, `IResumeTextAppService`, `IFileStorageAppService`, `ILinkedInSessionVault`, `IUserJobAppService`, `IBotStateAppService`, `IBotRunAppService`, `IBotQueueStoreAppService` (cross-tenant, CloudWorker only), `IBotJobQueueAppService`, `ICloudBotRunAppService`, `IBrowserPoolAppService` |

- **Request flow:** controller → domain service (`Domain.Saas`, throws `AppException` subclasses for business errors) → Infra.Interfaces contracts → Infra.Saas. Controllers never hold business rules.

- **Separate database:** `SaasDbContext` uses `SaasDatabase:ConnectionString` and puts every table (and its `__EFMigrationsHistory`) in the Postgres schema `saas`, so it can share the Worker's Postgres without touching its tables.
- **Multi-tenant:** user-owned entities have a `UserId` and a global query filter by `ICurrentUserAccessor.UserId` (the JWT `sub`). The local bot's `JobHistoryEntry` stays unchanged: the SaaS maps the derived `UserJob` (adds `UserId`, search, `JobStatus`) to `saas.job_history`; repositories set `UserId` on insert and refuse to save without a user. Use `IgnoreQueryFilters()` only for deliberate cross-tenant access.
- **Authentication:** ASP.NET Core Identity + JWT access tokens (15 min) + rotating refresh tokens (SHA-256 hash stored; reusing a rotated token revokes that client's sessions). E-mail confirmation required to log in; register/forgot-password/resend never reveal whether an e-mail exists. Data Protection keys live in `saas.data_protection_keys`.
- **Search preferences:** per-user job searches (`SearchPreference`, `saas.search_preferences`, max 10 per user) replace the local bot's `JobSearch` appsettings in the SaaS; CRUD at `/api/search-preferences` (`SearchPreferencesController` → `SearchPreferenceService`, validation in `Domain.Saas/Validators/SearchPreferenceValidator`). Defaults mirror `JobSearchSettings`; `CompatibilityThreshold` (0–1) replaces the local bot's fixed 0.6. The Api's appsettings holds only global config (no `JobSearch`/`LinkedIn`/`Resume`).
- **Resume:** `UserResume` (`saas.resumes`, one per user) + PDF in `IFileStorageAppService` (`LocalFileStorageAppService`, key `users/{userId}/resume/{id}.pdf`, server-generated). `PdfResumeTextAppService` extracts text (PdfPig) and converts to Markdown with OpenAI (prompt treats the resume as data); if the AI fails the upload keeps the plain text (`MarkdownGeneratedByAi=false`). Endpoints in `ResumeController` → `ResumeService` (validates PDF magic bytes, 5 MB, per-user rate limit `resume-upload`). The future cloud bot must use the user's `Markdown`/PDF instead of `Resume:MarkdownPath`.
- **LinkedIn session:** `LinkedInSession` (`saas.linkedin_sessions`, one per user) stores only ciphertext: Playwright storage state (preferred, no password) and optional e-mail/password. `LinkedInSessionVault` (`ILinkedInSessionVault`) encrypts with Data Protection, purpose `LinkedinBot.LinkedInSession.v1` + user id + field (values can't be moved across users/fields); on read, data under an older key re-encrypts **all** fields of the session (key rotation). Never log or return secrets (`LinkedInCredentials`/`LinkedInCredentialsInfo` override `ToString`). Endpoints in `LinkedInSessionController` → `LinkedInSessionService` (storage state accepted from the extension; keeps only `*.linkedin.com` cookies/origins; requires `li_at`). The future cloud bot reads the session through the vault.
- **Data Protection keys** are encrypted with the certificate `DataProtection:CertificatePath`/`CertificatePassword`; outside Development the Api refuses to start without it. `secrets/` and `*.pfx` are gitignored/dockerignored.
- **Scopes:** tokens carry `scope` = `web` (panel) or `extension`. The default **and fallback** authorization policy requires `scope=web`: endpoints are web-only unless marked `[AllowAnonymous]` or `[Authorize(Policy = AuthPolicies.Extension)]`. Controllers mixing web and extension actions set authorization per action (a class-level `[Authorize]` would be combined with the extension policy and block extension tokens).
- **ASP.NET Core dependencies stay in the Api** (e.g. Identity token providers): Console/Worker must keep needing only the .NET runtime.
- **Config (Api only):** `DataProtection`, `ResumeUpload`, `FileStorage`, `SaasDatabase`, `Jwt` (`SigningKey` required, ≥32 bytes, never the example placeholder), `Email` (SMTP; empty host = only logged), `WebApp:BaseUrl`, `Auth:RateLimitPerMinute` (default 10), `Swagger:Enabled`.
- **Cloud bot queue (CloudWorker):** Hangfire with Postgres storage (schema `BotQueue:HangfireSchema`, default `hangfire`). The recurring dispatcher queues runs for due searches (`SearchPreference.NextRunAt`), one active run per user, only for users not paused (`BotState`) who have a resume and a LinkedIn session. `BotRun` rows record `Queued/Running/Retrying/Succeeded/Skipped/DeadLetter`. Retries come from a global `AutomaticRetry` filter (`BotQueue:MaxAttempts`, `RetryDelaysSeconds`); after the last attempt the run is `DeadLetter` and the job stays in Hangfire's Failed list. Inside a job, `JobUserContext` (the worker's `ICurrentUserAccessor`) is set to the run's user, so tenant filters apply. `IBotQueueStoreAppService` uses `IgnoreQueryFilters()` on purpose and must never be registered in the Api. `ICloudBotRunAppService` = `Infra.Saas/AppServices/CloudBotRunAppService` (the local Worker's cycle per user: reuses `LinkedInSearchAppService`/`LinkedInApplyAppService`/`LinkedInAuthAppService` unchanged, constructed with per-user options, and `SaasChatGptAppService` with generic prompts and the user's resume).
- **Browser isolation (CloudWorker):** `PlaywrightBrowserPoolAppService` (`IBrowserPoolAppService`, singleton) — one Chromium per instance, a new context per run with the user's storage state, `CloudBrowser:MaxConcurrentContexts` semaphore, per-action timeout, context closed on cancellation (Playwright calls ignore tokens), watchdog for stuck contexts (`MaxContextMinutes`), relaunch after a crash. Never use the local bot's `IBrowserAppService` (single persistent profile) in the SaaS. Settings arrays (`RetryDelaysSeconds`) have no initializer: the configuration binder appends to existing arrays.
- **Job status flow (issue #11):** `UserJob.JobStatus`: `Found → Analyzed → Incompatible | AutoApply | ManualPending → Applied | Failed` (allowed changes in `Domain.Saas/Services/JobStatusFlow`; AutoApply may fall back to ManualPending; any non-final status may go to Failed). Every change is a `JobStatusTransition` row (`saas.job_status_transitions`: from, to, reason, score, date) written in the same transaction as the job (`SaasUserJobRepository`). The cloud bot records each step through `IJobTrackingService`; jobs left half-way continue in the next run, `ManualPending` waits for the user. Read endpoints `GET /api/jobs?status=A,B&searchPreferenceId=&page=&pageSize=` and `GET /api/jobs/{id}` (with transitions) in `JobsController` → `JobService` (web or extension). The local contract `IJobHistoryAppService` maps the local `Skipped` to `ManualPending`.
- **Panel bot endpoints:** `/api/bot` (status), `/api/bot/pause`, `/api/bot/resume` (`BotController` → `BotService`).
- **Migrations:** `dotnet ef migrations add <Name> --project LinkedinBot.Infra.Saas --startup-project LinkedinBot.Infra.Saas --context SaasDbContext --output-dir Data/Migrations`
- **Docker:** services `api` and `cloudworker` are in the `api` profile (`docker compose --profile api up --build`), so the default `docker compose up` still starts only Postgres + Worker.

## Versioning

GitVersion with ContinuousDelivery mode. Commit message prefixes trigger bumps: `major:`/`breaking` → major, `feat:` → minor, `fix:` → patch.
