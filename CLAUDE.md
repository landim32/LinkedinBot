# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Constitution

A constitution do projeto está em [`.specify/memory/constitution.md`](.specify/memory/constitution.md)
e é **inegociável**: leia-a antes de planejar ou implementar qualquer mudança e siga suas regras de
stack, convenções, estrutura de pastas e responsabilidades dos agentes.

- Componentes: backend (.NET) na raiz — bot local (`Console`, `Worker`) + camada SaaS (`Api`, `CloudWorker`)
- Agentes: `dotnet-developer` → projetos `LinkedinBot.*`; `qa-developer` → `LinkedinBot.Tests`/`LinkedinBot.ApiTests`;
  `analyst` → `docs/`, `README.md`, `specs/`; `devops-engineer` → Dockerfile, compose, workflows, `appsettings.*.json`
- Alterações na constitution só via `/speckit.constitution` (ou `/generate-constitution`).
- Commits com prefixo `fix:` por padrão (GitVersion); outro prefixo (`feat:`, `major:`...) só quando o
  usuário pedir.

## Build & Run

```bash
dotnet build                                    # Build all projects
dotnet run --project LinkedinBot.Console        # Run interactive console
dotnet run --project LinkedinBot.Worker         # Run headless worker
dotnet run --project LinkedinBot.Api            # Run SaaS HTTP API (see "SaaS" below)
dotnet run --project LinkedinBot.CloudWorker    # Run SaaS cloud bot queue (Hangfire; needs the SaaS Postgres)
docker compose up --build                       # Run Worker + Postgres in Docker
docker compose --profile console up linkedinbot --build  # Run Console in Docker
docker compose --profile api up --build         # Run SaaS API + CloudWorker (+ Postgres + Worker) in Docker
```

**Playwright install (Windows):**
```bash
powershell -Command "playwright install firefox"
```

**EF Core migrations:**
```bash
# Postgres
dotnet ef migrations add <Name> --project LinkedinBot.Infra.Postgres --startup-project LinkedinBot.Console --context JobHistoryDbContext --output-dir Data/Migrations
# Sqlite
dotnet ef migrations add <Name> --project LinkedinBot.Infra.Sqlite --startup-project LinkedinBot.Console --context SqliteJobHistoryDbContext --output-dir Data/Migrations
# SaaS (Postgres, schema "saas")
dotnet ef migrations add <Name> --project LinkedinBot.Infra.Saas --startup-project LinkedinBot.Infra.Saas --context SaasDbContext --output-dir Data/Migrations
```

All EF projects use **EF Core 9.x** on .NET 8 (use `dotnet-ef` 9.x). Check that the model matches the migrations with
`dotnet ef migrations has-pending-model-changes` (same arguments, without `add <Name>`).

```bash
```

Unit tests: `dotnet test LinkedinBot.Tests` (SaaS only; the local bot has no automated suite — see "SaaS → Tests").

## Architecture

Clean Architecture with 10 projects. Dependency flow: Console/Worker → Application → [Infra + Infra.Json + Infra.Postgres + Infra.Sqlite] → Infra.Interfaces → Domain → DTO.

| Project | Role | Key Files |
|---------|------|-----------|
| **DTO** | POCOs, settings classes, no dependencies | `Models/AppSettings.cs`, `Models/JobListing.cs`, `Models/CompatibilityResult.cs` |
| **Domain** | Business logic + service interfaces | `Services/JobAnalyzerService.cs` (threshold: 60% by default, or the given one), `Services/Interfaces/IChatGptService.cs` |
| **Infra.Interfaces** | Infrastructure contracts, uses `IPage` from Playwright | `AppServices/IBrowserAppService.cs`, `IJobHistoryAppService.cs`, `ILinkedIn*AppService.cs` |
| **Infra** | Playwright + OpenAI AppServices | `AppServices/` (Browser, Auth, Search, Apply, ChatGpt), `Constants/Selectors.cs` |
| **Infra.Json** | JSON file-based job history | `Repositories/JsonJobHistoryRepository.cs` |
| **Infra.Postgres** | Postgres job history (EF Core + Npgsql) | `Repositories/PostgresJobHistoryRepository.cs`, `Data/JobHistoryDbContext.cs` |
| **Infra.Sqlite** | SQLite job history (EF Core) | `Repositories/SqliteJobHistoryRepository.cs`, `Data/SqliteJobHistoryDbContext.cs` |
| **Application** | DI wiring only | `Initializer.cs` — `RegisterServices()` extension method |
| **Console** | Interactive entry point with Ctrl+C handling | `Program.cs` — orchestration loop with interactive pause |
| **Worker** | BackgroundService for Docker/headless | `Program.cs`, `LinkedInBotWorker.cs` — scoped DbContext per cycle; on login failure it stays paused (no retry) until restarted |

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
- **Current LinkedIn layouts (2026):** the login form uses generated ids and a hidden duplicate form, so login fields are matched by `autocomplete`/label and only `:visible` elements; "Entrar" is found by role. In Easy Apply, radio groups have the question in a `<p>` before the `fieldset`, empty `<label>`s drawn as the radio circle and visually hidden inputs (select by clicking the label); validation errors are plain-text `<p>` messages matched by `Selectors.FormErrorTextPattern`. Review/Next both check that the step advanced; a field rejected by the form is asked to the AI again once.
- **Browser engine** is config-selectable via `Browser:Engine`: `firefox` (default, Console and Worker) | `chromium` (uses `Channel`). Firefox is the default because LinkedIn refused the e-mail verification code from headless Chromium. Chromium and Firefox profiles are not compatible, so each engine needs its own `UserDataDir` (default `./user-data/firefox`).
- **Login verification code:** with `LinkedIn:VerificationCodeFromConsole=true` the bot asks for LinkedIn's e-mail code on stdin (`ConsoleLineReader`), for up to `LinkedIn:VerificationCodeTimeoutMinutes` (default 15). Default `false` keeps the original behaviour (wait 120 s for the verification in the browser window).

### DI Lifetimes

- **Singleton:** `ChatGptService`, `BrowserService`, `JsonJobHistoryRepository`
- **Transient:** LinkedIn services (`Auth`, `Search`, `Apply`), `JobAnalyzerService`
- **Scoped:** `PostgresJobHistoryRepository`, `SqliteJobHistoryRepository` (per-scope DbContext)
- **SaaS** (`SaasInitializer`): **Scoped** — `SaasDbContext`, `CurrentUserContext` (+ `ICurrentUserContext`/`ICurrentUserAccessor`), repositories (`SaasJobHistoryRepository`, `SaasUserRepository`, `SaasSearchPreferenceRepository`, `SaasResumeRepository`, `SaasLinkedInSessionRepository`, `SaasBotStateRepository`, `SaasBotRunRepository`), validators and services (`AuthService`, `SearchPreferenceService`, `ResumeService`, `LinkedInSessionService`, `BotService`); **Singleton** — `PasswordHashAppService`, `JwtTokenAppService`, `LocalFileStorageAppService`, `PdfResumeTextAppService`, `UserDataProtector` and the Data Protection key ring
- **Cloud bot** (`RegisterCloudBot`, CloudWorker only): **Scoped** — `SaasBotQueueStoreRepository` (`IBotQueueStoreAppService`), `BotDispatchService`, `BotRunService`, `CloudBotRunAppService`, the Hangfire jobs `BotRunJob` / `DispatchDueSearchesJob` (Hangfire opens one DI scope per job); per bot cycle (a further scope opened by `CloudBotRunAppService`): `CloudRunContext`, `CloudBotCycleAppService`, `CloudJobRoutingService`, `SaasChatGptAppService` (replaces the local `IChatGptService`) and `IOptions<JobSearchSettings>` / `IOptions<LinkedInSettings>` / `IOptions<ResumeSettings>` built from `CloudRunContext` (the local LinkedIn services stay **Transient** and are resolved only there); **Singleton** — `HangfireBotJobQueueAppService`, the Hangfire client/storage and `PlaywrightBrowserPoolAppService` (`IBrowserPoolAppService`)

## Configuration

All settings use `IOptions<T>` pattern. Section names: `LinkedIn`, `OpenAI`, `JobSearch`, `Browser`, `DataConnection`, `Resume`. All persistence-related settings are consolidated under `DataConnection`:

```json
"DataConnection": {
  "Provider": "sqlite",              // sqlite | postgres | json
  "FilePath": "",                     // used by json provider only
  "ConnectionString": "Data Source=job-history.db"  // used by sqlite/postgres providers
}
```

Other bot settings added for the current LinkedIn layouts: `Browser:Engine` (`firefox` default | `chromium`), `LinkedIn:VerificationCodeFromConsole` (default `false`) and `LinkedIn:VerificationCodeTimeoutMinutes` (default `15`).

Sensitive files (`appsettings.json`, `resume.md`) are gitignored — only `.example` variants are tracked.

## Conventions

- Async methods suffixed with `Async`
- Private readonly fields prefixed with `_`
- All LinkedIn DOM selectors go in `Selectors.cs` (pt-BR localized button text)
- Structured logging with Serilog: `Information` for user-visible actions, `Debug` for details, `Warning` for recoverable errors
- Use the `/dotnet-architecture` skill when creating new entities, services, or repositories — it covers all layers in order

## Docker

Single parametrized `Dockerfile` with `ARG PROJECT` (defaults to Console). `docker-compose.yml` services: `postgres` (16-alpine), `worker` (auto-migrates on startup), `linkedinbot` (console, optional profile; also Firefox, profile `/app/user-data/firefox`). The Postgres password comes only from `POSTGRES_PASSWORD` in `.env` (required: compose refuses to start without it); the Worker and API connection strings use `Password=${POSTGRES_PASSWORD}`. Worker overrides: `DataConnection__Provider=postgres`, `DataConnection__ConnectionString=...`, `Browser__Headless=true`, `Browser__Engine=firefox` (`Browser__UserDataDir=/app/user-data/firefox`).

The compose Worker already runs with `stdin_open: true`, `tty: true` and `LinkedIn__VerificationCodeFromConsole=true` (the browser and code settings can be changed in `.env`, see `.env.example`). When LinkedIn asks for the e-mail code, run `docker attach linkedinbot-worker` and type only the code (detach with Ctrl+P, Ctrl+Q — Ctrl+C stops the bot). If the login fails the Worker pauses instead of exiting, so `restart: unless-stopped` does not loop into new logins; resume with `docker compose restart worker`. Login screenshots go to `./docker-debug`; `.env`, `docker-compose.override.yml` and `docker-debug/` are gitignored.

## SaaS (LinkedinBot.Api) — additive layer

The SaaS is built **on top of** the local bot without changing it: Console/Worker, their `Initializer.RegisterServices()`, the `Infra.Json/Postgres/Sqlite` projects, their database and migrations stay as in the original bot. SaaS code goes in new projects/files only. The cloud bot (#10) reuses the local LinkedIn services, so it made three backward-compatible changes to them (the local behavior is unchanged): `IJobAnalyzerService.EvaluateJobAsync(job, threshold)` overload (the old one keeps 0.6), `Browser:SaveDiagnostics` (default `true`) read by `LinkedInApplyAppService`, and the apply flow no longer logs form answers, pre-filled values or select options (constitution, Principle V).

| Project / file | Role |
|---|---|
| **Api** | ASP.NET Core host. `Program.cs` — `RegisterServices()` + `RegisterSaas()` + `RegisterSaasAuth()` + `RegisterSaasKeyEncryption()`, SaaS migrations (`MigrateSaasDatabaseAsync()`), host pipeline (forwarded headers, exception handler, Swagger, `UseAuthentication` → current user → `UseAuthorization` → rate limiter, `/health`); `Middleware/CurrentUserMiddleware.cs` — sets the scoped current user from the JWT `sub` claim (`UseApiCurrentUser()`, after `UseAuthentication()`); `Extensions/ApiSetup.cs` — controllers, Swagger (`SwaggerSettings`, Bearer scheme), `GlobalExceptionHandler`, `ForwardedHeadersOptions`, health checks, `AddApiAuthentication()` (JWT bearer from the `JwtSettings` registered by `RegisterSaasAuth`), `AddApiRateLimiting()` (`RateLimitSettings`: policy `Auth/RateLimitPolicies.AUTH` on register/login, per client IP; policy `RESUME` on resume upload/regenerate, per user); `Filters/ResumeUploadSizeLimitAttribute` (request body limit from `ResumeUpload:MaxSizeBytes`); `Extensions/ClaimsPrincipalExtensions.cs` — `User.GetUserId()` (claim `sub`, `long`). `Controllers/` — thin controllers deriving from `LinkedinBotControllerBase` (`Execute` maps `AppException` → HTTP status + `{ message }`, `ValidationException` → `ValidationProblemDetails`), `AuthController` (`api/auth`: `register`, `login`, `me`; `[Authorize]` on the class, `[AllowAnonymous]` on register/login), `SearchPreferencesController` (`api/search-preferences` CRUD, `[Authorize]`), `ResumeController` (`api/resume`: upload, get, `markdown` edit/regenerate, `file` download, delete; `[Authorize]`), `LinkedInSessionController` (`api/linkedin-session`: status, `storage-state`, `credentials`, disconnect; `[Authorize]`), `BotController` (`api/bot`: status, `pause`, `resume`; `[Authorize]`), `VersionController`; the base exposes `CurrentUserId`. `Handlers/GlobalExceptionHandler.cs` — any other exception is logged at `Error` and answered with 500 + generic `{ message }` (never `ex.Message`) |
| **Domain.Saas** | SaaS entities (`Models/User.cs`, `Models/UserJob.cs`, `Models/SearchPreference.cs`, `Models/UserResume.cs`, `Models/LinkedInSession.cs`, `Models/BotState.cs`, `Models/BotRun.cs` (+ `BotRunStatus`, fixed `REASON_*` messages), `Models/DueSearch.cs` — plain classes, no framework types) and business services: `Services/AuthService`, `Services/SearchPreferenceService`, `Services/ResumeService`, `Services/LinkedInSessionService`, `Services/BotService` (panel: status/pause/resume), `Services/BotDispatchService`, `Services/BotRunService` and `Services/CloudJobRoutingService` (CloudWorker; `Models/CloudJobDecision.cs`) (interfaces in `Services/Interfaces/`), with the repositories they consume in `Repositories/Interfaces/` (`IUserRepository`, `ISearchPreferenceRepository`, `IResumeRepository`, `ILinkedInSessionRepository`, `IBotStateRepository`, `IBotRunRepository`, and `IBotQueueStoreAppService` — the dispatcher's cross-user store). Input validation with FluentValidation in `Validators/` (skill `dotnet-fluent-validation`: `SearchPreferenceInsertInfoValidator`, `ResumeMarkdownUpdateInfoValidator`, `LinkedInCredentialsInfoValidator`; `ValidateOrThrowAsync()` turns the result into the business `ValidationException`, camelCase fields). Depends only on `Infra.Interfaces` + `DTO` + `Microsoft.Extensions.*` abstractions + `FluentValidation` |
| **Infra.Saas** | SaaS database: `Data/SaasDbContext.cs` (single database, schema `saas`, per-user query filters), `Repositories/SaasJobHistoryRepository` (local bot's `IJobHistoryAppService` over the current user's `user_jobs`), `Repositories/SaasUserRepository` (`IUserRepository`; duplicate e-mail → `ConflictException`), `Repositories/SaasSearchPreferenceRepository` (`ISearchPreferenceRepository`; limit check + insert in one serializable transaction, retried on serialization failure), `Repositories/SaasResumeRepository` (`IResumeRepository`; one per user, concurrent first upload → `ConflictException`), `Repositories/SaasLinkedInSessionRepository` (`ILinkedInSessionRepository`; one per user, concurrent first save → `ConflictException`), `Repositories/SaasBotStateRepository` / `SaasBotRunRepository` (the user's pause switch and runs), `Repositories/SaasBotQueueStoreRepository` (`IBotQueueStoreAppService`: the **only** `IgnoreQueryFilters()` — due searches of all users, run insert guarded by the partial unique index, stale-run sweep), `Repositories/SaasDataProtectionKeyRepository` (Data Protection key ring in `saas.data_protection_keys`), `Jobs/BotRunJob` (sets the run's user on the job scope, per-user distributed lock, then `IBotRunService`) and `Jobs/DispatchDueSearchesJob` (recurring, `[DisableConcurrentExecution]`), `AppServices/HangfireBotJobQueueAppService` (`IBotJobQueueAppService`), `AppServices/CloudBotRunAppService` (`ICloudBotRunAppService`: the run — user's search/resume/session, isolated browser context, cycle in its own scope, refreshed cookies saved again), `AppServices/CloudBotCycleAppService` (the local Worker's cycle with the local LinkedIn services, `IJobAnalyzerService` with the search's threshold and `ICloudJobRoutingService`), `AppServices/CloudRunContext` (the run's settings), `AppServices/PlaywrightBrowserPoolAppService` (`IBrowserPoolAppService`), `AppServices/SaasChatGptAppService` (`IChatGptService` with the user's resume, `OpenAI:Endpoint`), `AppServices/UserDataProtector` (`IUserDataProtector`, purpose bound to user + field; `Unprotect(..., out requiresMigration)` flags values under a rotated key), `AppServices/LocalFileStorageAppService` (`IFileStorageAppService`), `AppServices/PdfResumeTextAppService` (`IResumeTextAppService`: PdfPig + OpenAI/compatible via `OpenAI:Endpoint`), `AppServices/CurrentUserContext` (scoped current user), `AppServices/JwtTokenAppService` + `AppServices/PasswordHashAppService` (dotnet-auth) |
| **Application/SaasInitializer.cs** | `RegisterSaas()` — SaaS DI (separate from `Initializer.cs`; must run after `RegisterServices()`, replaces the local job history; also registers the search preferences, resume and LinkedIn session repositories, validators and services (Scoped), file storage, PDF/AI conversion, `IUserDataProtector` and Data Protection (Singleton)); `RegisterSaasAuth()` — `JwtSettings` (validated: the API does not start without a ≥32-byte `Jwt:Secret`), password hash, JWT, user repository, `AuthService`; `RegisterSaasKeyEncryption()` — `DataProtectionSettings` (key lifetime ≥ 7 days, certificate required outside Development); `MigrateSaasDatabaseAsync()`; `RegisterCloudBot()` (CloudWorker, after `RegisterSaas()`) — `BotQueueSettings` (validated, fail fast), dispatcher store, dispatcher/run services, jobs, Hangfire client + Postgres storage (schema `BotQueue:HangfireSchema`) + global `AutomaticRetry` (`MaxAttempts - 1` retries, then Failed = dead-letter); `CloudBrowser` + `Browser` validated (fail fast: `Browser:Headless=true`, `Browser:SaveDiagnostics=false`, `MaxContextMinutes` > `BotQueue:RunTimeoutMinutes`), browser pool, cycle and per-run settings; `ScheduleCloudBotDispatcher()` — recurring dispatcher every minute (idempotent) |
| **CloudWorker** | Hangfire host of the cloud bot. `Program.cs` — `RegisterServices()` + `RegisterSaas()` + `RegisterCloudBot()` + `RegisterSaasKeyEncryption()` (same certificate as the Api), `ScheduleCloudBotDispatcher()`; `Extensions/CloudWorkerSetup.cs` — only `AddHangfireServer` (`WorkerCount`, queues `bot` + `default`, from `IOptions<BotQueueSettings>`). References only `Application` + `DTO`; does not apply migrations (the Api does) |
| **Infra.Interfaces** | SaaS contracts: `ICurrentUserAccessor` (`long UserId`, 0 = none) and `ICurrentUserContext` (`SetUser`); `IJwtTokenAppService`, `IPasswordHashAppService`, `IFileStorageAppService`, `IResumeTextAppService`, `IUserDataProtector`, `IBotJobQueueAppService`, `ICloudBotRunAppService` (primitive types only), `IBrowserPoolAppService` / `IBrowserSession` (expose only `IPage`, the accepted exception) |
| **DTO** | Business exceptions in `Exceptions/AppExceptions.cs`; API settings in `Models/ApiSettings.cs` (`SwaggerSettings`, section `Swagger`); `Models/SaasSettings.cs` (`SaasDatabase`, `ResumeUpload`, `FileStorage`, `DataProtection`); `Models/JwtSettings.cs` (`Jwt`, `RateLimit`), `Models/BotQueueSettings.cs` (`BotQueue`), `Models/CloudBrowserSettings.cs` (`CloudBrowser`), `Models/UserRoles.cs`; request/response DTOs in `Auth/AuthDtos.cs` (`RegisterInfo`, `LoginInfo`, `AuthResult`, `UserInfo` — never the hash) and `SearchPreferences/SearchPreferenceDtos.cs` (`SearchPreferenceInsertInfo`, `SearchPreferenceInfo`), `Resumes/ResumeDtos.cs` (`ResumeInfo`, `ResumeMarkdownUpdateInfo`), `LinkedInSessions/LinkedInSessionDtos.cs` (`LinkedInSessionInfo`, `LinkedInCredentialsInfo`, `LinkedInCredentials` — `ToString()` masks e-mail and password), `Bot/BotDtos.cs` (`BotStatusInfo`, `BotScheduleInfo`, `BotRunInfo`). No packages, no entities |
| **Tests** | `LinkedinBot.Tests` — xUnit + Moq unit tests (skill `dotnet-test`), folders mirror the source layers (`API/`, `Application/`, `Infra/`); SaaS database tests use in-memory SQLite (`Infra/SaasTestDatabase.cs`) and the Npgsql model metadata |
| **ApiTests** | `LinkedinBot.ApiTests` — xUnit + Flurl.Http + FluentAssertions against a running API (skill `dotnet-test-api`); `ApiBaseUrl` in `appsettings.Test.json` or env var. `ApiTestFixture` logs in with `Auth:Email`/`Auth:Password` (env `Auth__Email`/`Auth__Password`; registers the account if it does not exist) |

- **Separate database:** `SaasDbContext` uses `SaasDatabase:ConnectionString` and puts every table (and its `__EFMigrationsHistory`) in the Postgres schema `saas`, so it can share the Worker's Postgres without touching its tables.
- **Per-user data isolation (no tenants):** every user-owned entity has a `user_id` (FK to `users`) and a global query filter by `ICurrentUserAccessor.UserId`. The current user is set once per scope through `ICurrentUserContext` — by the API from the JWT `sub` claim, by background jobs from their payload — never from the body, query or headers. Repositories set `UserId` on insert and refuse to save without a user. `IgnoreQueryFilters()` only in the CloudWorker dispatcher, never exposed by the API.
- **Database conventions** (constitution): snake_case tables/columns, `{entity}_id bigint` identity keys, `{table}_pkey`, `fk_{parent}_{child}`, `ClientSetNull` (never Cascade), `timestamp without time zone` (UTC), `varchar` with MaxLength, enums as `integer`.
- **Migrations on startup:** `SaasDatabase:ApplyMigrationsOnStartup` (default `true`). With several API replicas, set it to `false` and apply the migrations once before the rollout.
- **Authentication** (skill `dotnet-auth`, constitution "Autenticação e Segurança"): JWT Bearer HS256, **90 days** (`Jwt:ExpirationDays`), `Jwt:Secret` ≥ 32 bytes (env `Jwt__Secret`, never in Git), issuer/audience `linkedinbot`; claims `sub` (long userId), `email`, `name`, `jti`, `role` (`user`); `MapInboundClaims = false`. Passwords with `PasswordHasher` (PBKDF2, rehash on login). No refresh token: when the token expires the client logs in again. Login failures always return the same 401 message, and an unknown e-mail still runs a hash check (no enumeration by response time). Never log passwords, hashes or tokens.
- **Search preferences:** per-user job searches (`SearchPreference`, `saas.search_preferences`, max `SearchPreference.MAX_PER_USER` = 10) replace the local bot's `JobSearch` section in the SaaS (the local bot keeps reading it). CRUD at `api/search-preferences`; defaults mirror `JobSearchSettings`; `CompatibilityThreshold` (0–1) replaces the local bot's fixed 0.6; `next_run_at` is reserved for the CloudWorker dispatcher. The limit is enforced in the repository (count + insert in a serializable transaction), so concurrent requests cannot exceed it. `enabled` has `DEFAULT true` in the database but EF always sends the value (`ValueGeneratedNever`).
- **Resume:** one per user (`UserResume`, `saas.resumes`, unique `user_id`). Upload checks size (413), PDF magic bytes (415), page count/timeout/text (422) before calling the AI; if the AI fails the extracted text is kept (`markdown_generated_by_ai = false`). The PDF goes to `IFileStorageAppService` under `users/{userId}/resume/{guid}.pdf` (TODO(deploy): local `api-data` volume until production storage is decided). **Encryption at rest:** file name, extracted text, Markdown and the PDF bytes are encrypted with `IUserDataProtector` (Data Protection, purpose `LinkedinBot.Saas` → `user:{id}` → field); columns `encrypted_*` sized by `UserResume.EncryptedMaxLength()`. Keys live in `saas.data_protection_keys`; `RegisterSaasKeyEncryption()` encrypts them with `DataProtection:CertificatePath` (required outside Development, fail fast). Never log resume content or exception messages from the AI/PDF (they can quote the resume).
- **LinkedIn session:** one per user (`LinkedInSession`, `saas.linkedin_sessions`, unique `user_id`), only ciphertext: the Playwright storage state (preferred — no password) and optional e-mail/password, each encrypted with `IUserDataProtector` (purposes `linkedin-session.storage-state` / `.email` / `.password`). `PUT api/linkedin-session/storage-state` takes the raw JSON body, read with a hard 256 KB cap (chunked bodies too → 413), parsed with `JsonDocument` (wrong JSON types are ignored, never a 500), keeps only `*.linkedin.com` cookies and `https` LinkedIn origins and requires a non-empty `li_at` (expired → 400). Credentials are validated with FluentValidation. **Key rotation:** Data Protection creates a new key every `DataProtection:KeyLifetimeDays` (default 90); when a value is read under an older key, every field of the session is encrypted again with the current one. A value that can no longer be decrypted reads as missing (the user reconnects). Never log or return the storage state, the e-mail or the password. The cloud bot reads them with `GetStorageStateAsync()` / `GetCredentialsAsync()` inside a job scope with the user set, and keeps refreshed cookies with `GetVersionAsync()` / `TryRefreshStorageStateAsync()` (see the cloud bot cycle). Key rotation does not change `updated_at`, so it does not count as a change by the user.
- **Cloud bot queue (#9):** `LinkedinBot.CloudWorker` + Hangfire (Postgres storage, schema `hangfire`). `DispatchDueSearchesJob` runs every minute (one at a time across instances): it first moves runs active for longer than `BotQueueSettings.MaxRunLifetime()` to dead-letter (`REASON_ABANDONED`), then queues one `BotRun` (`saas.bot_runs`) per due search of users that are not paused (`saas.bot_states`), have a resume and a LinkedIn session and no active run. **One active run per user** is enforced by the partial unique index `ix_bot_runs_user_id_active` (`status IN (1, 2, 3)`). A failed enqueue only skips that search (its `next_run_at` moves only after the job is queued). A failed insert or delete of a run (e.g. the search was deleted meanwhile) detaches the run from the shared context and rethrows, so it only skips that search and never breaks the saves of the rest of the batch. `BotRunJob` carries `botRunId` + `userId`, sets the user on the job scope **before** any data access, takes a per-user distributed lock and calls `BotRunService` (reads through the user-filtered repositories). The Hangfire storage (`SaasInitializer.CloudBotStorageOptions`, checked at startup by `ValidateCloudBotStorageOptions`) uses a sliding invisibility timeout, so a running job is never handed to a second worker; the per-user lock is not renewed, so its `DistributedLockTimeout` is `BotQueue:RunTimeoutMinutes` + 5 min. The invisibility timeout is 1 min longer than the lock (`RunTimeoutMinutes` + 6), so the job of a crashed worker comes back only after its user lock expired (sooner, the retries would all fail on the lock). Retries: `BotQueue:MaxAttempts` / `RetryDelaysSeconds`; status `Retrying` → `DeadLetter`. `bot_runs.reason` only holds fixed messages (`BotRun.REASON_*`), never `ex.Message` (the detail stays in the log). Deleting a search clears `search_preference_id` of its runs (history kept, no Cascade). `api/bot` shows the status and pauses/resumes.
- **Cloud bot cycle (#10):** one Chromium per CloudWorker instance and **one new browser context per run** with the user's storage state: contexts share no cookies, storage or cache, which is how each user gets an isolated browser (constitution, Principle IV) at a fraction of the memory of a browser per user. At most `CloudBrowser:MaxConcurrentContexts` contexts per instance; every action/navigation times out after `ActionTimeoutSeconds`; the run timeout (`BotQueue:RunTimeoutMinutes`) closes the context; a watchdog closes contexts open longer than `MaxContextMinutes` and signals `IBrowserSession.Closed`, so the run stops (failed attempt, retried) and the jobs not processed yet are **not** recorded as failed; a crashed browser is relaunched on the next run. The cycle is the local Worker's: the local `LinkedInSearch/Apply/AuthAppService` resolved through DI with the user's settings (`CloudRunContext` → scoped `IOptions<...>`), `JobAnalyzerService` with the search's `CompatibilityThreshold`, and `CloudJobRoutingService` (Domain.Saas) deciding dismiss / apply (Easy Apply) / skip (external — the cloud never sends external applications). `InteractivePrompt=false`: unrecognized forms are skipped. Login: stored credentials → local login flow; storage state only → must reach the feed, else `REASON_LINKEDIN_LOGIN_FAILED`. The resume PDF is decrypted to a private temporary folder (`0700`/`0600`) for the Easy Apply upload and deleted at the end of the run. After a completed cycle the refreshed cookies are saved again (encrypted), **only if the session is still the one the run started with**: the run takes `GetVersionAsync()` (row id + `updated_at`) before it reads the cookies and ends with `TryRefreshStorageStateAsync(version, ...)`, one conditional `UPDATE` (only the storage state, its expiry and cookie count). If the user disconnected, reconnected, sent a new session or edited the credentials meanwhile, the cookies are discarded (logged without any session data) and the user's change stands; the run never creates a session nor touches the credentials, and its result does not change. `user_jobs.reason` holds fixed messages (`UserJob.REASON_*`) or the AI's reasoning, never `ex.Message`; an unreadable AI response becomes `REASON_AI_UNREADABLE`. `Browser:SaveDiagnostics` (local default `true`) must be `false` in the CloudWorker (the Easy Apply screenshots/HTML hold the filled form); the apply flow never logs form answers, pre-filled values or select options. `CloudBrowser:ChromiumSandbox` (default `true`) needs a non-root user; docker compose sets it to `false` because the image runs as root (TODO(deploy)).
- **Rate limit:** `RateLimit:AuthPerMinute` (default 10) per client IP on register/login; `RateLimit:ResumePer10Minutes` (default 5) per user on resume upload/regenerate. Raise them (`RateLimit__AuthPerMinute`, `RateLimit__ResumePer10Minutes`) when running the API tests.
- **ASP.NET Core dependencies stay in the Api** (Swagger, current-user middleware): Console/Worker must keep needing only the .NET runtime.
- **Swagger** is always on in Development; elsewhere only with `Swagger:Enabled=true` (`SWAGGER_ENABLED=true` in docker compose; default `false`).
- **Exit code:** a fatal startup error is logged and the process exits with code 1.

- **Docker:** services `api` and `cloudworker` are in the `api` profile (`docker compose --profile api up --build`), so the default `docker compose up` still starts only Postgres + Worker. `cloudworker` has no `container_name`, so it scales with `--scale cloudworker=N`.

### Tests

```bash
dotnet test LinkedinBot.Tests                   # unit tests
dotnet run --project LinkedinBot.Api --no-launch-profile --urls http://localhost:5000  # in another terminal
dotnet test LinkedinBot.ApiTests                # API tests (ApiBaseUrl, default http://localhost:5000; the API needs Postgres)
```

## Versioning

GitVersion with ContinuousDelivery mode. Commit message prefixes trigger bumps: `major:`/`breaking` → major, `feat:` → minor, `fix:` → patch.
