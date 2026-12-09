# Implementation Plan: External Application Mode

**Branch**: `001-external-apply-mode` | **Date**: 2026-09-04 | **Spec**: [spec.md](./spec.md)
**Input**: Feature specification from `/specs/001-external-apply-mode/spec.md`

## Summary

Extend the bot from "Easy Apply only" to a three-mode applicator. A new `ApplicationMode` setting
(`EasyApplyOnly` | `ExternalOnly` | `Both`) drives the LinkedIn search filter, the per-posting routing
decision, and a startup guard that forbids headless operation whenever external postings can be
processed.

For external postings the bot clicks LinkedIn's apply button, captures the employer page that opens in
a **new tab**, and runs AI-assisted field filling on it — reusing the existing question-answering
service but never activating a submit/navigation control. The tab is left open for the human. A
configurable ceiling on simultaneously open assisted-fill tabs pauses the run when reached, reusing
the existing interactive-pause callback pattern.

The technical approach centres on **extracting the existing form-filling logic** out of
`LinkedInApplyAppService` into a container-scoped, reusable filler, so LinkedIn's modal and an unknown
employer page are both just "a container with fields", differing only in which interactions are
permitted.

## Technical Context

**Language/Version**: C# / .NET 8.0 (unchanged; constitution forbids multi-targeting)
**Primary Dependencies**: Microsoft.Playwright 1.49.0, OpenAI SDK 2.1.0, EF Core 8.0.11 (Npgsql +
Sqlite), Serilog, Microsoft.Extensions.Hosting — no new packages required
**Storage**: Existing pluggable job history (sqlite default | postgres | json); one additive schema
change requiring a migration per EF provider
**Testing**: No automated test suite exists (constitution Principle V). Verification is a real run of
`LinkedinBot.Console` in each mode, plus `dotnet build` clean
**Target Platform**: Windows/Linux desktop with a visible Chromium for external modes; Docker/headless
remains supported for `EasyApplyOnly` only
**Project Type**: Clean Architecture solution, 10 projects, console + worker hosts
**Performance Goals**: Not throughput-bound. One AI call per unmapped field; assisted fill of a
typical employer page should complete in under ~60s so the human is not left waiting
**Constraints**: Never submit or activate buttons on external sites; never exceed the tab ceiling;
default configuration must reproduce today's behaviour exactly
**Scale/Scope**: Single user, one browser context, tens of postings per cycle, tab ceiling in single
digits

### Resolved unknowns

All items that began as NEEDS CLARIFICATION were resolved in [research.md](./research.md). The two
that changed the design materially:

1. **Easy Apply detection is currently wrong.** `.jobs-apply-button` is present on *both* Easy Apply
   and external postings, so today every posting with an apply button is classified `IsEasyApply =
   true`. External postings are therefore already being misrouted into the Easy Apply flow. This
   feature must fix classification (button text / external-link icon), not merely consume it.
2. **A "new tab" is not something we open — it is something we catch.** LinkedIn's external apply
   button opens the employer page itself via `target="_blank"`. The correct mechanism is
   `IBrowserContext.RunAndWaitForPageAsync`, with a same-tab-navigation fallback for postings that
   navigate in place.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

Derived from `.specify/memory/constitution.md` v1.0.0.

**Initial evaluation (pre-Phase 0)**: PASS — no violations anticipated.
**Post-design re-evaluation (post-Phase 1)**: PASS — see per-gate notes below.

- [x] **I. Layering** — PASS. New contracts (`IExternalApplyAppService`, extended
      `IBrowserAppService`) go in `Infra.Interfaces` (depends only on `DTO`). Implementations go in
      `Infra`. `ApplicationMode` and the new settings/DTOs go in `DTO`. Console/Worker gain no new
      project references and continue to see only `Infra.Interfaces`. No reverse reference introduced.
- [x] **II. Dependency Inversion & Composition** — PASS. `ExternalApplyAppService` registered
      Transient in `Application/Initializer.cs` alongside the other LinkedIn AppServices; the shared
      `FormFieldFiller` is a plain collaborator constructed inside Infra, not a DI-registered service,
      so no new lifetime risk. No registration added outside `Initializer.cs`. `IChatGptService`
      remains owned by `Domain`.
- [x] **III. Configuration** — PASS. `ApplicationMode`, `MaxOpenTabs`, and `ExternalAssistedFill` are
      strongly typed on existing settings classes in `DTO/Models/AppSettings.cs`, bound via
      `IOptions<T>`, placed in the existing `JobSearch` and `Browser` sections (no new section), and
      mirrored into every tracked `appsettings*.json` and `.example` variant. No secrets added.
- [x] **IV. LinkedIn Integration** — PASS. Every new selector — the external-apply button text, the
      external-link icon, and the generic external-form field selectors — is declared in
      `Infra/Constants/Selectors.cs` (external ones under a nested `ExternalForm` class). The flow
      degrades: a posting whose destination never opens is recorded failed and the run continues.
- [x] **V. Observability & Conventions** — PASS. `Information` for tab opened / posting routed /
      pause reached, `Debug` for per-field fill detail, `Warning` for unfillable fields and missed
      destinations, `Error` for aborts. External URLs are logged; resume content and credentials are
      not. `Async` suffix and `_` field prefix throughout.
- [x] **Persistence parity** — PASS. The single additive schema change (external destination +
      fields-filled count on `JobHistoryEntry`) ships a migration for **both** `Infra.Postgres` and
      `Infra.Sqlite`. The JSON provider needs no migration. `IJobHistoryAppService` is unchanged, so
      all three providers stay behaviourally identical.
- [x] **Docs** — PASS. `CLAUDE.md` is updated in the same change: new configuration keys, the
      `ApplicationMode`/headless constraint, and the new AppService with its DI lifetime.

**No entries in Complexity Tracking** — the design introduces no constitutional deviation.

## Project Structure

### Documentation (this feature)

```text
specs/001-external-apply-mode/
├── plan.md              # This file
├── spec.md              # Feature specification
├── research.md          # Phase 0 output
├── data-model.md        # Phase 1 output
├── quickstart.md        # Phase 1 output
├── contracts/           # Phase 1 output
│   ├── service-contracts.md
│   └── configuration-contract.md
└── checklists/
    └── requirements.md
```

### Source Code (repository root)

Existing Clean Architecture layout. Files marked **NEW** are added by this feature; the rest are
modified.

```text
LinkedinBot.DTO/
└── Models/
    ├── AppSettings.cs              # + ApplicationMode, MaxOpenTabs, ExternalAssistedFill
    ├── ApplicationMode.cs          # NEW - enum: EasyApplyOnly | ExternalOnly | Both
    ├── ApplicationResult.cs        # + ApplicationStatus.PreparedExternally
    ├── ExternalApplySession.cs     # NEW - destination, tab index, fields filled, opened-at
    ├── AssistedFillResult.cs       # NEW - filled / skipped / failed field counts
    ├── JobListing.cs               # + ApplyKind (replaces bare IsEasyApply semantics)
    └── JobHistoryEntry.cs          # + ExternalUrl, FieldsFilled

LinkedinBot.Domain/
└── Services/
    └── JobRoutingService.cs        # NEW - mode -> per-posting decision (pure business rule)

LinkedinBot.Infra.Interfaces/
└── AppServices/
    ├── IBrowserAppService.cs       # + OpenTabAsync / GetAssistedTabs / CloseTabAsync
    └── IExternalApplyAppService.cs # NEW - PrepareApplicationAsync

LinkedinBot.Infra/
├── AppServices/
│   ├── BrowserAppService.cs        # + tab enumeration and creation
│   ├── ExternalApplyAppService.cs  # NEW - capture destination tab, run assisted fill
│   ├── LinkedInApplyAppService.cs  # refactored to delegate filling to FormFieldFiller
│   └── LinkedInSearchAppService.cs # mode-driven f_AL filter + fixed ApplyKind detection
├── Forms/
│   └── FormFieldFiller.cs          # NEW - container-scoped filler shared by both flows
└── Constants/
    └── Selectors.cs                # + external apply button/icon + ExternalForm selectors

LinkedinBot.Infra.Postgres/Data/Migrations/   # NEW migration (external columns)
LinkedinBot.Infra.Sqlite/Data/Migrations/     # NEW migration (external columns)

LinkedinBot.Application/
└── Initializer.cs                  # + ExternalApplyAppService registration + headless guard

LinkedinBot.Console/Program.cs      # + routing, tab-limit pause prompt
LinkedinBot.Worker/LinkedInBotWorker.cs  # + routing, non-interactive ceiling handling

appsettings.json / appsettings.example.json (root + Worker)  # new keys
```

**Structure Decision**: No new projects. The feature fits the existing ten-project layout: business
routing rule in `Domain`, contracts in `Infra.Interfaces`, Playwright/AI work in `Infra`, wiring in
`Application`. A new `Infra/Forms/` folder holds the extracted filler because it is shared
infrastructure logic used by two AppServices and does not belong to either one.

## Implementation Phases

### Phase A — Foundation (blocking)

1. `ApplicationMode` enum and `ApplyKind` on `JobListing`; new settings properties with defaults that
   preserve today's behaviour (`ApplicationMode = EasyApplyOnly`).
2. Fix Easy Apply classification in `LinkedInSearchAppService` (button text / external-link icon).
3. Mode-driven `f_AL` filter in `BuildSearchUrl()`.
4. Headless-vs-mode guard in `Initializer.RegisterServices()` — throws before any browser launches,
   matching the existing Postgres connection-string precedent.

### Phase B — Reusable filler (blocking)

5. Extract `FormFieldFiller` from `LinkedInApplyAppService` (text, textarea, select, radio, label
   resolution, placeholder detection, numeric sanitisation), parameterised by container locator and an
   `InteractionPolicy` that governs what may be activated.
6. Re-point `LinkedInApplyAppService` at it and confirm the Easy Apply flow is unchanged.

### Phase C — External flow (US1, P1 — MVP)

7. `IBrowserAppService` tab APIs; `ExternalApplyAppService` capturing the destination via
   `RunAndWaitForPageAsync` with same-tab fallback.
8. Assisted fill on load and on each self-initiated navigation, under the restrictive policy.
9. `PreparedExternally` status, history columns, migrations for both EF providers.
10. Console/Worker routing through `JobRoutingService`.

### Phase D — Tab budget (US2, P2)

11. Live tab counting, pre-open ceiling check, interactive pause reusing the existing prompt pattern,
    clean cycle end in non-interactive hosts.

### Phase E — Modes & compatibility (US3, P3)

12. `Both` mode routing; regression pass in default mode; `CLAUDE.md` and `appsettings` updates.

## Complexity Tracking

> No Constitution Check violations. Table intentionally empty.
