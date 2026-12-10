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

## Docker

Single parametrized `Dockerfile` with `ARG PROJECT` (defaults to Console). `docker-compose.yml` services: `postgres` (16-alpine), `worker` (auto-migrates on startup), `linkedinbot` (console, optional profile). Worker overrides: `DataConnection__Provider=postgres`, `DataConnection__ConnectionString=...`, `Browser__Headless=true`, `Browser__Channel=chromium`.

## SaaS (LinkedinBot.Api) — additive layer

The SaaS is built **on top of** the local bot without changing it: Console/Worker, their `Initializer.RegisterServices()`, the `Infra.Json/Postgres/Sqlite` projects, their database and migrations stay as in the original bot. SaaS code goes in new projects/files only.

| Project / file | Role |
|---|---|
| **Api** | ASP.NET Core host. `Program.cs` — `RegisterServices()` + host pipeline (forwarded headers, exception handler, Swagger, `/health`); `Extensions/ApiSetup.cs` — controllers, Swagger (`SwaggerSettings`), `GlobalExceptionHandler`, `ForwardedHeadersOptions`, health checks. `Controllers/` — thin controllers deriving from `LinkedinBotControllerBase` (`Execute` maps `AppException` → HTTP status + `{ message }`, `ValidationException` → `ValidationProblemDetails`), e.g. `VersionController`. `Handlers/GlobalExceptionHandler.cs` — any other exception is logged at `Error` and answered with 500 + generic `{ message }` (never `ex.Message`) |
| **DTO** | Business exceptions in `Exceptions/AppExceptions.cs`; API settings in `Models/ApiSettings.cs` (`SwaggerSettings`, section `Swagger`) |
| **Tests** | `LinkedinBot.Tests` — xUnit + Moq unit tests (skill `dotnet-test`), folders mirror the source layers (`API/Controllers`, `API/Handlers`) |
| **ApiTests** | `LinkedinBot.ApiTests` — xUnit + Flurl.Http + FluentAssertions against a running API (skill `dotnet-test-api`); `ApiBaseUrl` in `appsettings.Test.json` or env var. No login yet: add it to `ApiTestFixture` when the `dotnet-auth` endpoints arrive |

- **ASP.NET Core dependencies stay in the Api** (Swagger): Console/Worker must keep needing only the .NET runtime.
- **Swagger** is always on in Development; elsewhere only with `Swagger:Enabled=true` (`SWAGGER_ENABLED=true` in docker compose; default `false`).
- **Exit code:** a fatal startup error is logged and the process exits with code 1.

- **Docker:** service `api` is in the `api` profile (`docker compose --profile api up --build`), so the default `docker compose up` still starts only Postgres + Worker.

### Tests

```bash
dotnet test LinkedinBot.Tests                   # unit tests
dotnet run --project LinkedinBot.Api --no-launch-profile --urls http://localhost:5000  # in another terminal
dotnet test LinkedinBot.ApiTests                # API tests (ApiBaseUrl, default http://localhost:5000)
```

## Versioning

GitVersion with ContinuousDelivery mode. Commit message prefixes trigger bumps: `major:`/`breaking` → major, `feat:` → minor, `fix:` → patch.
