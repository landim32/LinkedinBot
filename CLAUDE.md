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
docker compose up --build                       # Run Worker + Postgres in Docker
docker compose --profile console up linkedinbot --build  # Run Console in Docker
docker compose --profile api up --build         # Run SaaS API (+ Postgres + Worker) in Docker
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

## Docker

Single parametrized `Dockerfile` with `ARG PROJECT` (defaults to Console). `docker-compose.yml` services: `postgres` (16-alpine), `worker` (auto-migrates on startup), `linkedinbot` (console, optional profile). Worker overrides: `DataConnection__Provider=postgres`, `DataConnection__ConnectionString=...`, `Browser__Headless=true`, `Browser__Channel=chromium`.

## SaaS (LinkedinBot.Api) — additive layer

The SaaS is built **on top of** the local bot without changing it: Console/Worker, their `Initializer.RegisterServices()`, the `Infra.Json/Postgres/Sqlite` projects, their database and migrations stay as in the original bot. SaaS code goes in new projects/files only.

| Project / file | Role |
|---|---|
| **Api** | ASP.NET Core host. `Program.cs` — `RegisterServices()` + `RegisterSaas()` + `RegisterSaasAuth()`, SaaS migrations (`MigrateSaasDatabaseAsync()`), host pipeline (forwarded headers, exception handler, Swagger, `UseAuthentication` → current user → `UseAuthorization` → rate limiter, `/health`); `Middleware/CurrentUserMiddleware.cs` — sets the scoped current user from the JWT `sub` claim (`UseApiCurrentUser()`, after `UseAuthentication()`); `Extensions/ApiSetup.cs` — controllers, Swagger (`SwaggerSettings`, Bearer scheme), `GlobalExceptionHandler`, `ForwardedHeadersOptions`, health checks, `AddApiAuthentication()` (JWT bearer from the `JwtSettings` registered by `RegisterSaasAuth`), `AddApiRateLimiting()` (`RateLimitSettings`, policy `Auth/RateLimitPolicies.AUTH` on register/login, per client IP); `Extensions/ClaimsPrincipalExtensions.cs` — `User.GetUserId()` (claim `sub`, `long`). `Controllers/` — thin controllers deriving from `LinkedinBotControllerBase` (`Execute` maps `AppException` → HTTP status + `{ message }`, `ValidationException` → `ValidationProblemDetails`), `AuthController` (`api/auth`: `register`, `login`, `me`; `[Authorize]` on the class, `[AllowAnonymous]` on register/login), `SearchPreferencesController` (`api/search-preferences` CRUD, `[Authorize]`), `VersionController`; the base exposes `CurrentUserId`. `Handlers/GlobalExceptionHandler.cs` — any other exception is logged at `Error` and answered with 500 + generic `{ message }` (never `ex.Message`) |
| **Domain.Saas** | SaaS entities (`Models/User.cs`, `Models/UserJob.cs`, `Models/SearchPreference.cs` — plain classes, no framework types) and business services: `Services/AuthService`, `Services/SearchPreferenceService` (interfaces in `Services/Interfaces/`), with the repositories they consume in `Repositories/Interfaces/` (`IUserRepository`, `ISearchPreferenceRepository`). Input validation with FluentValidation in `Validators/` (skill `dotnet-fluent-validation`: `SearchPreferenceInsertInfoValidator`; `ValidateOrThrowAsync()` turns the result into the business `ValidationException`, camelCase fields). Depends only on `Infra.Interfaces` + `DTO` + `Microsoft.Extensions.*` abstractions + `FluentValidation` |
| **Infra.Saas** | SaaS database: `Data/SaasDbContext.cs` (single database, schema `saas`, per-user query filters), `Repositories/SaasJobHistoryRepository` (local bot's `IJobHistoryAppService` over the current user's `user_jobs`), `Repositories/SaasUserRepository` (`IUserRepository`; duplicate e-mail → `ConflictException`), `Repositories/SaasSearchPreferenceRepository` (`ISearchPreferenceRepository`; limit check + insert in one serializable transaction, retried on serialization failure), `AppServices/CurrentUserContext` (scoped current user), `AppServices/JwtTokenAppService` + `AppServices/PasswordHashAppService` (dotnet-auth) |
| **Application/SaasInitializer.cs** | `RegisterSaas()` — SaaS DI (separate from `Initializer.cs`; must run after `RegisterServices()`, replaces the local job history; also registers the search preferences repository, validator and service, all Scoped); `RegisterSaasAuth()` — `JwtSettings` (validated: the API does not start without a ≥32-byte `Jwt:Secret`), password hash, JWT, user repository, `AuthService`; `MigrateSaasDatabaseAsync()` |
| **Infra.Interfaces** | SaaS contracts: `ICurrentUserAccessor` (`long UserId`, 0 = none) and `ICurrentUserContext` (`SetUser`); `IJwtTokenAppService`, `IPasswordHashAppService` (primitive types only) |
| **DTO** | Business exceptions in `Exceptions/AppExceptions.cs`; API settings in `Models/ApiSettings.cs` (`SwaggerSettings`, section `Swagger`); `Models/SaasSettings.cs` (`SaasDatabase`); `Models/JwtSettings.cs` (`Jwt`, `RateLimit`), `Models/UserRoles.cs`; request/response DTOs in `Auth/AuthDtos.cs` (`RegisterInfo`, `LoginInfo`, `AuthResult`, `UserInfo` — never the hash) and `SearchPreferences/SearchPreferenceDtos.cs` (`SearchPreferenceInsertInfo`, `SearchPreferenceInfo`). No packages, no entities |
| **Tests** | `LinkedinBot.Tests` — xUnit + Moq unit tests (skill `dotnet-test`), folders mirror the source layers (`API/`, `Application/`, `Infra/`); SaaS database tests use in-memory SQLite (`Infra/SaasTestDatabase.cs`) and the Npgsql model metadata |
| **ApiTests** | `LinkedinBot.ApiTests` — xUnit + Flurl.Http + FluentAssertions against a running API (skill `dotnet-test-api`); `ApiBaseUrl` in `appsettings.Test.json` or env var. `ApiTestFixture` logs in with `Auth:Email`/`Auth:Password` (env `Auth__Email`/`Auth__Password`; registers the account if it does not exist) |

- **Separate database:** `SaasDbContext` uses `SaasDatabase:ConnectionString` and puts every table (and its `__EFMigrationsHistory`) in the Postgres schema `saas`, so it can share the Worker's Postgres without touching its tables.
- **Per-user data isolation (no tenants):** every user-owned entity has a `user_id` (FK to `users`) and a global query filter by `ICurrentUserAccessor.UserId`. The current user is set once per scope through `ICurrentUserContext` — by the API from the JWT `sub` claim, by background jobs from their payload — never from the body, query or headers. Repositories set `UserId` on insert and refuse to save without a user. `IgnoreQueryFilters()` only in the CloudWorker dispatcher, never exposed by the API.
- **Database conventions** (constitution): snake_case tables/columns, `{entity}_id bigint` identity keys, `{table}_pkey`, `fk_{parent}_{child}`, `ClientSetNull` (never Cascade), `timestamp without time zone` (UTC), `varchar` with MaxLength, enums as `integer`.
- **Migrations on startup:** `SaasDatabase:ApplyMigrationsOnStartup` (default `true`). With several API replicas, set it to `false` and apply the migrations once before the rollout.
- **Authentication** (skill `dotnet-auth`, constitution "Autenticação e Segurança"): JWT Bearer HS256, **90 days** (`Jwt:ExpirationDays`), `Jwt:Secret` ≥ 32 bytes (env `Jwt__Secret`, never in Git), issuer/audience `linkedinbot`; claims `sub` (long userId), `email`, `name`, `jti`, `role` (`user`); `MapInboundClaims = false`. Passwords with `PasswordHasher` (PBKDF2, rehash on login). No refresh token: when the token expires the client logs in again. Login failures always return the same 401 message, and an unknown e-mail still runs a hash check (no enumeration by response time). Never log passwords, hashes or tokens.
- **Search preferences:** per-user job searches (`SearchPreference`, `saas.search_preferences`, max `SearchPreference.MAX_PER_USER` = 10) replace the local bot's `JobSearch` section in the SaaS (the local bot keeps reading it). CRUD at `api/search-preferences`; defaults mirror `JobSearchSettings`; `CompatibilityThreshold` (0–1) replaces the local bot's fixed 0.6; `next_run_at` is reserved for the CloudWorker dispatcher. The limit is enforced in the repository (count + insert in a serializable transaction), so concurrent requests cannot exceed it. `enabled` has `DEFAULT true` in the database but EF always sends the value (`ValueGeneratedNever`).
- **Rate limit:** `RateLimit:AuthPerMinute` (default 10) per client IP on register/login. Raise it (`RateLimit__AuthPerMinute`) when running the API tests.
- **ASP.NET Core dependencies stay in the Api** (Swagger, current-user middleware): Console/Worker must keep needing only the .NET runtime.
- **Swagger** is always on in Development; elsewhere only with `Swagger:Enabled=true` (`SWAGGER_ENABLED=true` in docker compose; default `false`).
- **Exit code:** a fatal startup error is logged and the process exits with code 1.

- **Docker:** service `api` is in the `api` profile (`docker compose --profile api up --build`), so the default `docker compose up` still starts only Postgres + Worker.

### Tests

```bash
dotnet test LinkedinBot.Tests                   # unit tests
dotnet run --project LinkedinBot.Api --no-launch-profile --urls http://localhost:5000  # in another terminal
dotnet test LinkedinBot.ApiTests                # API tests (ApiBaseUrl, default http://localhost:5000; the API needs Postgres)
```

## Versioning

GitVersion with ContinuousDelivery mode. Commit message prefixes trigger bumps: `major:`/`breaking` → major, `feat:` → minor, `fix:` → patch.
