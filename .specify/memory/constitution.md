<!--
Sync Impact Report
==================
Version change: (uninitialized template) → 1.0.0
Bump rationale: MAJOR/initial ratification. The file previously contained only
unfilled template placeholders; this is the first concrete adoption of the
constitution, so it establishes the 1.0.0 baseline.

Modified principles:
  - [PRINCIPLE_1_NAME] → I. Clean Architecture Layering (NON-NEGOTIABLE)
  - [PRINCIPLE_2_NAME] → II. Dependency Inversion & Centralized Composition
  - [PRINCIPLE_3_NAME] → III. Configuration-Driven Behavior
  - [PRINCIPLE_4_NAME] → IV. Resilient LinkedIn Integration
  - [PRINCIPLE_5_NAME] → V. Observability & Naming Conventions

Added sections:
  - Technology & Persistence Constraints (was [SECTION_2_NAME])
  - Development Workflow & Quality Gates (was [SECTION_3_NAME])

Removed sections: none

Dates: RATIFICATION_DATE is backdated to 2026-02-11, the repository's initial commit, so the
principles are recorded as governing the project from its start. LAST_AMENDED_DATE is 2026-09-04,
the date this document was authored.

Templates requiring updates:
  ✅ .specify/templates/plan-template.md — Constitution Check gates filled in
  ✅ .specify/templates/spec-template.md — reviewed, no constitution-driven
     mandatory sections added or removed; no change required
  ✅ .specify/templates/tasks-template.md — reviewed; test tasks remain OPTIONAL,
     consistent with Principle V and the "no tests in this project" reality
  ✅ CLAUDE.md — source of these principles, already aligned; no change required
  ✅ README.md — reviewed, describes the same architecture; no change required

Follow-up TODOs: none. All placeholders resolved.
-->

# LinkedinBot Constitution

## Core Principles

### I. Clean Architecture Layering (NON-NEGOTIABLE)

The dependency flow is fixed and MUST NOT be violated:
`Console/Worker → Application → [Infra + Infra.Json + Infra.Postgres + Infra.Sqlite] → Infra.Interfaces → Domain → DTO`.

- `DTO` MUST have zero project dependencies; it holds POCOs and settings classes only.
- `Infra.Interfaces` MUST depend only on `DTO`. It MUST NOT reference `Domain` or any `Infra` project.
- `Console` and `Worker` MUST NOT reference any `Infra*` implementation project. They reference
  `Application`, `Infra.Interfaces`, `Domain`, and `DTO` only.
- No layer may reference a layer that sits above it in the flow. Circular project references are forbidden.
- New code MUST be placed in the layer that owns its responsibility: POCOs in `DTO`, business rules
  and service interfaces in `Domain`, infrastructure contracts in `Infra.Interfaces`, external-system
  implementations in an `Infra*` project, DI wiring in `Application`.

**Rationale**: The layering is what keeps browser automation, AI calls, and three interchangeable
persistence providers from leaking into business logic. A single reverse reference collapses the
substitutability that the whole design exists to provide.

### II. Dependency Inversion & Centralized Composition

- An abstraction is owned by the layer that *consumes* it, not the layer that implements it.
  `IChatGptService` lives in `Domain` because `JobAnalyzerService` depends on it — not in
  `Infra.Interfaces` where its implementation lives.
- All DI registration MUST happen in `Application/Initializer.cs` via `RegisterServices()`.
  No other project may call `IServiceCollection` registration methods.
- Every registration MUST declare an intentional lifetime:
  - **Singleton**: `ChatGptService`, `BrowserService`, `JsonJobHistoryRepository`
  - **Transient**: LinkedIn AppServices (`Auth`, `Search`, `Apply`), `JobAnalyzerService`
  - **Scoped**: `PostgresJobHistoryRepository`, `SqliteJobHistoryRepository` (per-scope `DbContext`)
- A repository backed by a `DbContext` MUST be Scoped, and consumers MUST resolve it inside a scope
  (the Worker creates one scope per cycle).
- Exposing `IPage` (Playwright) through `Infra.Interfaces` is an accepted, deliberate exception to
  full abstraction, because `Console`/`Worker` orchestrate browser interaction directly. It MUST NOT
  be used as precedent for leaking other third-party types across layers.

**Rationale**: One composition root makes the object graph auditable in a single file, and explicit
lifetimes are the only defense against captive-dependency bugs when a Scoped `DbContext` meets a
Singleton browser session.

### III. Configuration-Driven Behavior

- All settings MUST be consumed through the `IOptions<T>` pattern with a strongly typed settings class
  in `DTO/Models`. Direct `IConfiguration` indexing outside `Initializer.cs` is forbidden.
- Configuration sections are: `LinkedIn`, `OpenAI`, `JobSearch`, `Browser`, `DataConnection`, `Resume`.
  Adding a section requires adding its settings class and registering it in `RegisterServices()`.
- All persistence configuration MUST stay consolidated under the single `DataConnection` section
  (`Provider`, `ConnectionString`, `FilePath`). Persistence settings MUST NOT be scattered into other
  sections or into `ConnectionStrings`.
- The job-history provider MUST remain selectable at runtime via `DataConnection:Provider`
  (`sqlite` default | `postgres` | `json`). Every provider MUST satisfy `IJobHistoryAppService`
  identically; callers MUST NOT branch on which provider is active.
- Behavior that differs between hosts MUST be expressed as configuration, not as duplicated code —
  `InteractivePrompt` (`true` in Console, `false` in Worker) is the reference example.
- Secrets MUST NOT be committed. `appsettings.json` and `resume.md` stay gitignored; only `.example`
  variants are tracked, and every new setting MUST be added to the `.example` file.

**Rationale**: The same binaries run interactively on a developer machine and headless in Docker.
Configuration is the seam that makes that possible without a second code path to maintain.

### IV. Resilient LinkedIn Integration

- Every LinkedIn DOM selector MUST be declared in `Infra/Constants/Selectors.cs`. Inline selector
  strings in AppServices, Console, or Worker are forbidden.
- Selector text is pt-BR localized; multi-language detection MUST be handled inside the selector
  constants or the AppService that owns it, never duplicated at call sites.
- LinkedIn DOM breakage is expected and MUST be recoverable by editing `Selectors.cs` alone.
- Automation flows MUST degrade rather than crash: an unrecognized form element pauses for input when
  `InteractivePrompt` is `true` and is skipped with a `Warning` when it is `false`.
- The AI compatibility gate MUST remain in `Domain/Services/JobAnalyzerService.cs` with its
  configurable confidence threshold (default 60%). Application decisions MUST NOT be made in Infra.

**Rationale**: The single most likely cause of a production break is LinkedIn changing its markup.
Confining that blast radius to one constants file turns an outage into a one-line fix.

### V. Observability & Naming Conventions

- Structured logging with Serilog is mandatory at these levels:
  - `Information` — user-visible actions (job found, application submitted, cycle started)
  - `Debug` — step detail (selector matched, field filled, AI prompt/response summary)
  - `Warning` — recoverable failures (skipped form, dismissed job, retryable navigation error)
  - `Error` — failures that abort the current job or cycle
- Credentials, resume contents, and API keys MUST NOT be logged at any level.
- Naming: async methods suffixed `Async`; private readonly fields prefixed `_`; interfaces prefixed `I`.
- Versioning is GitVersion ContinuousDelivery. Commit prefixes drive bumps and MUST be used:
  `major:`/`breaking` → MAJOR, `feat:` → MINOR, `fix:` → PATCH.
- This project has no automated test suite. Verification is therefore performed by building and running
  the affected host (`dotnet build`, then `dotnet run --project LinkedinBot.Console` or `.Worker`).
  Any change that adds a test project MUST have it wired into `LinkedinBot.sln`.

**Rationale**: With no test suite, logs are the only record of what the bot did against a live site.
Log discipline is this project's substitute for test coverage.

## Technology & Persistence Constraints

- Target framework is **.NET 8.0** across every project. Multi-targeting requires an amendment.
- Pinned core dependencies: Microsoft.Playwright 1.49.0, OpenAI SDK 2.1.0, EF Core 8.0.11
  (+ Npgsql for Postgres, Microsoft.EntityFrameworkCore.Sqlite for SQLite), Serilog,
  Microsoft.Extensions.Hosting. Adding a dependency to `Domain` or `DTO` is forbidden — those layers
  stay framework-free apart from `Microsoft.Extensions.*` abstractions.
- There are exactly four Infra projects with non-overlapping scope: `Infra` (browser + AI AppServices),
  `Infra.Json`, `Infra.Postgres`, `Infra.Sqlite`. A fifth persistence provider MUST follow the same
  shape: its own project, its own `DbContext`/store, an `IJobHistoryAppService` implementation, and a
  new `case` in the provider switch — nothing else changes.
- EF Core schema changes MUST ship a migration for **every** EF-backed provider, generated with the
  documented commands:
  - Postgres: `--project LinkedinBot.Infra.Postgres --context JobHistoryDbContext --output-dir Data/Migrations`
  - Sqlite: `--project LinkedinBot.Infra.Sqlite --context SqliteJobHistoryDbContext --output-dir Data/Migrations`
  Leaving one provider un-migrated is a broken build in disguise and MUST NOT be merged.
- Docker builds use the single parametrized `Dockerfile` with `ARG PROJECT` (defaults to Console).
  A new deployable host is a new compose service, not a second Dockerfile.
- The Worker MUST apply migrations on startup and MUST run with `Browser__Headless=true`.

## Development Workflow & Quality Gates

- `dotnet build` MUST succeed with no new warnings before any change is considered complete.
- Changes that touch the browser or apply flow MUST be exercised against a real run of the affected
  host before merge, since no automated tests can cover them.
- When creating a new entity, service, or repository, the `/dotnet-architecture` skill MUST be used —
  it walks the layers in the required order and prevents misplaced files.
- Every change MUST be checked against Principles I–III before merge:
  1. Does any project reference violate the dependency flow?
  2. Is every new abstraction owned by its consuming layer, and registered only in `Initializer.cs`?
  3. Is every new setting strongly typed, sectioned correctly, and mirrored into the `.example` file?
- Documentation drift is a defect. A change to architecture, configuration sections, DI lifetimes, or
  build commands MUST update `CLAUDE.md` in the same commit.
- Commit messages MUST carry a GitVersion prefix so releases version themselves.

## Governance

This constitution supersedes all other development practices for this repository. Where `CLAUDE.md`,
`README.md`, or a skill gives guidance that conflicts with a principle here, this document wins, and
the conflicting document MUST be corrected.

**Amendment procedure**: Amendments are proposed as a commit that (a) edits this file, (b) updates the
Sync Impact Report at the top, and (c) updates every dependent artifact listed there in the same
commit. An amendment that changes the dependency flow, the layer boundaries, or the composition-root
rule requires an explicit migration note describing how existing code is brought into compliance.

**Versioning policy**: This constitution is versioned semantically and independently of the
application's GitVersion number.

- **MAJOR** — a principle is removed or redefined in a backward-incompatible way (e.g. permitting
  `Console` to reference `Infra`, or relocating the composition root).
- **MINOR** — a principle or normative section is added, or existing guidance is materially expanded.
- **PATCH** — clarifications, wording, typo fixes, and other non-semantic refinements.

**Compliance review**: Every review MUST verify compliance with Principles I–V. Any deviation MUST be
recorded in the Complexity Tracking table of the relevant `plan.md`, with the specific need that
justifies it and the reason the simpler compliant alternative was rejected. An undocumented deviation
is a blocking defect. Complexity is not justified by preference; it is justified by a named constraint.

Use `CLAUDE.md` for day-to-day runtime development guidance; it is the operational companion to this
constitution and MUST remain consistent with it.

**Version**: 1.0.0 | **Ratified**: 2026-02-11 | **Last Amended**: 2026-09-04
