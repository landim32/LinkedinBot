---
description: "Task list for External Application Mode"
---

# Tasks: External Application Mode

**Input**: Design documents from `/specs/001-external-apply-mode/`
**Prerequisites**: [plan.md](./plan.md), [spec.md](./spec.md), [research.md](./research.md),
[data-model.md](./data-model.md), [contracts/](./contracts/), [quickstart.md](./quickstart.md)

**Tests**: No test tasks are generated. The specification does not request tests and the project has
no automated test suite — constitution Principle V makes verification a real run of the affected host.
Verification tasks reference the numbered scenarios in `quickstart.md`.

**Organization**: Tasks are grouped by user story so each can be implemented and verified independently.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependency on an incomplete task)
- **[Story]**: Which user story the task belongs to (US1, US2, US3)

## Path Conventions

Existing Clean Architecture solution at the repository root. Paths are given relative to
`C:\repos\LinkedinBot\`. No new projects are created.

---

## Phase 1: Setup

**Purpose**: Establish the baseline that FR-031 and SC-005 are measured against.

- [X] T001 Confirm a clean starting build by running `dotnet build` at the repository root; record any pre-existing warnings so new ones are distinguishable later
- [ ] T002 Capture the pre-change behaviour baseline for regression comparison: run `dotnet run --project LinkedinBot.Console` for one cycle in the current configuration and save the Serilog output from `logs/` plus a snapshot of `job-history.db` to a scratch location outside the repository

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Types, business rule, selector fixes, shared filler, configuration, and schema that every
user story depends on.

**⚠️ CRITICAL**: No user story work can begin until this phase is complete.

### Data types (DTO layer)

- [X] T003 [P] Create the `ApplicationMode` enum (`EasyApplyOnly`, `ExternalOnly`, `Both`) in `LinkedinBot.DTO/Models/ApplicationMode.cs`
- [X] T004 [P] Create the `AssistedFillResult` class with `Filled`, `SkippedUnmappable`, `Failed`, and `BlockedByPolicy` counters in `LinkedinBot.DTO/Models/AssistedFillResult.cs`
- [X] T005 [P] Append `PreparedExternally` as the last member of the `ApplicationStatus` enum in `LinkedinBot.DTO/Models/ApplicationResult.cs`, preserving existing ordinal values
- [X] T006 [P] Add nullable `ExternalUrl` (string) and `FieldsFilled` (int) properties to `LinkedinBot.DTO/Models/JobHistoryEntry.cs`
- [X] T007 Declare the `ApplyKind` enum (`None`, `EasyApply`, `External`), add the `Kind` and `ExternalApplyUrl` properties, and convert `IsEasyApply` into a computed property returning `Kind == ApplyKind.EasyApply` in `LinkedinBot.DTO/Models/JobListing.cs`
- [X] T008 Create the `ExternalApplySession` class (`Job`, `DestinationUrl`, `OpenedAt`, `Fill`, `PagesFilled`) in `LinkedinBot.DTO/Models/ExternalApplySession.cs` (depends on T004, T007)
- [X] T009 Remove the `EasyApply` bool, add `ApplicationMode` (string, default `"EasyApplyOnly"`) and `ExternalAssistedFill` (bool, default `true`) to `JobSearchSettings`, and add `MaxOpenTabs` (int, default `5`) to `BrowserSettings`, all in `LinkedinBot.DTO/Models/AppSettings.cs`

### Business rule (Domain layer)

- [X] T010 Create `IJobRoutingService` with `RouteDecision Route(ApplicationMode mode, ApplyKind kind)`, plus the `RouteAction` enum and `RouteDecision` record struct, in `LinkedinBot.Domain/Services/Interfaces/IJobRoutingService.cs` (depends on T003, T007)
- [X] T011 Implement `JobRoutingService` covering the full mode/kind decision table from `data-model.md`, with a skip reason naming the active mode, in `LinkedinBot.Domain/Services/JobRoutingService.cs` (depends on T010)

### Selectors and search (Infra layer)

- [X] T012 Add the external-apply button text, the external-link icon selector, and a nested `ExternalForm` static class holding the generic employer-form field selectors to `LinkedinBot.Infra/Constants/Selectors.cs`
- [X] T013 Fix the pre-existing misclassification in `ScrapeJobDetailsAsync` by assigning `JobListing.Kind` from the apply button's rendered text rather than the mere presence of `.jobs-apply-button`, per research R1, in `LinkedinBot.Infra/AppServices/LinkedInSearchAppService.cs` (depends on T007, T012)
- [X] T014 Change `BuildSearchUrl()` to append `f_AL=true` only when the mode is `EasyApplyOnly`, reading the mode from `JobSearchSettings` instead of the removed `EasyApply` bool, in `LinkedinBot.Infra/AppServices/LinkedInSearchAppService.cs` (depends on T009, T013)

### Shared form filler (Infra layer)

- [X] T015 Create `FormFieldFiller` and the `InteractionPolicy` enum (`Full`, `FillOnly`) in `LinkedinBot.Infra/Forms/FormFieldFiller.cs`, moving the text input, textarea, select, radio group, label resolution, placeholder detection, and numeric sanitisation logic out of `LinkedInApplyAppService` and scoping it to a container `ILocator`; return an `AssistedFillResult` (depends on T004, T012)
- [X] T016 Enforce the `FillOnly` policy inside `FormFieldFiller`: refuse buttons, submit/reset/image inputs, and links; prefer `CheckAsync` on radio and checkbox inputs over clicking labels; assert the page URL is unchanged after each interaction and stop filling that page if it changed, in `LinkedinBot.Infra/Forms/FormFieldFiller.cs` (depends on T015)
- [X] T017 Re-point `LinkedInApplyAppService` at `FormFieldFiller` under the `Full` policy, deleting the now-duplicated private fill methods while leaving `ApplyToJobAsync`'s signature and behaviour unchanged, in `LinkedinBot.Infra/AppServices/LinkedInApplyAppService.cs` (depends on T015, T016)

### Configuration and wiring (Application layer)

- [X] T018 Add configuration validation to `RegisterServices()` in `LinkedinBot.Application/Initializer.cs`: parse `JobSearch:ApplicationMode` case-insensitively and throw on an unknown value, throw when an external-capable mode is combined with `Browser:Headless=true` using the message from `contracts/configuration-contract.md`, and reject a negative `Browser:MaxOpenTabs` (depends on T009, T011)
- [X] T019 Register `IJobRoutingService` as Transient in `LinkedinBot.Application/Initializer.cs` (depends on T011, T018)
- [X] T020 [P] Replace `"EasyApply"` with `"ApplicationMode": "EasyApplyOnly"` and `"ExternalAssistedFill": true` under `JobSearch`, and add `"MaxOpenTabs": 5` under `Browser`, in `appsettings.json` and `appsettings.example.json` at the repository root
- [X] T021 [P] Apply the same key changes to `LinkedinBot.Worker/appsettings.json` and `LinkedinBot.Worker/appsettings.example.json`, stating `"ApplicationMode": "EasyApplyOnly"` explicitly so the headless constraint is visible where someone would change it

### Schema migrations

- [X] T022 Generate the additive Postgres migration with `dotnet ef migrations add AddExternalApplyColumns --project LinkedinBot.Infra.Postgres --startup-project LinkedinBot.Console --context JobHistoryDbContext --output-dir Data/Migrations` (depends on T006)
- [X] T023 Generate the matching Sqlite migration with `dotnet ef migrations add AddExternalApplyColumns --project LinkedinBot.Infra.Sqlite --startup-project LinkedinBot.Console --context SqliteJobHistoryDbContext --output-dir Data/Migrations` (depends on T006, T022 — run after T022 because both build `LinkedinBot.Console`)

### Foundation checkpoint

- [ ] T024 Verify the foundation: run `dotnet build` clean, then run `dotnet run --project LinkedinBot.Console` in default mode and confirm against the T002 baseline that Easy Apply behaviour is unchanged (quickstart.md scenario 1)

**Checkpoint**: Foundation ready — user story implementation can begin.

---

## Phase 3: User Story 1 - Pursue external jobs with the form pre-filled (Priority: P1) 🎯 MVP

**Goal**: For each compatible non-Easy-Apply posting, open the employer's application page in its own
tab, fill every field that maps to resume data, click nothing, and leave the tab for the human.

**Independent Test**: Set `ApplicationMode` to `ExternalOnly`, run one cycle, and confirm the search
returns non-Easy-Apply postings, each compatible one opens in its own tab on the employer's site,
fields are populated, and nothing was submitted.

### Implementation

- [X] T025 [US1] Add `OpenTabAsync`, `GetAssistedTabs`, `CountAssistedTabs`, and `CaptureNewTabAsync` to `LinkedinBot.Infra.Interfaces/AppServices/IBrowserAppService.cs` per `contracts/service-contracts.md`, keeping `IBrowserContext` out of the signature
- [X] T026 [US1] Implement the new tab members in `LinkedinBot.Infra/AppServices/BrowserAppService.cs`, treating `_context.Pages[0]` as the LinkedIn tab and computing assisted-tab counts live from `_context.Pages` on every call so tabs closed by the human immediately free budget (depends on T025)
- [X] T027 [US1] Create `IExternalApplyAppService` with `PrepareApplicationAsync(IPage linkedInPage, JobListing job, CancellationToken)` returning `ExternalApplySession?` in `LinkedinBot.Infra.Interfaces/AppServices/IExternalApplyAppService.cs` (depends on T008)
- [X] T028 [US1] Implement destination capture in `LinkedinBot.Infra/AppServices/ExternalApplyAppService.cs`: click LinkedIn's apply button inside `CaptureNewTabAsync`, fall back to detecting same-tab navigation and reopening the captured URL in a deliberate new tab, and return `null` without leaving an orphan tab when neither happens, per research R2 (depends on T012, T026, T027)
- [X] T029 [US1] Add assisted fill to `LinkedinBot.Infra/AppServices/ExternalApplyAppService.cs`: run `FormFieldFiller` under `FillOnly` on first load, re-run on each self-initiated navigation via `FrameNavigated` capped by `JobSearch:MaxFormSteps`, skip filling entirely when `ExternalAssistedFill` is false, and accumulate counts into the session (depends on T016, T028)
- [X] T030 [US1] Guarantee the exit contract in `LinkedinBot.Infra/AppServices/ExternalApplyAppService.cs`: never close the assisted tab on any path including failure and cancellation, and return `linkedInPage` to the posting URL before returning (depends on T029)
- [X] T031 [US1] Register `IExternalApplyAppService` → `ExternalApplyAppService` as Transient alongside the other LinkedIn services in `LinkedinBot.Application/Initializer.cs` (depends on T028)
- [X] T032 [US1] Route postings through `IJobRoutingService` in `LinkedinBot.Console/Program.cs`: keep compatibility analysis before routing, call `PrepareApplicationAsync` for `PrepareExternal`, record `PreparedExternally` with `ExternalUrl` and `FieldsFilled`, skip Easy Apply postings with the mode reason, and do not call `DismissJobAsync` for externally prepared postings (depends on T011, T030)
- [X] T033 [US1] Apply the same routing, recording, and no-dismiss rules in `LinkedinBot.Worker/LinkedInBotWorker.cs` (depends on T011, T030)
- [X] T034 [US1] Extend the cycle summary in `LinkedinBot.Console/Program.cs` to report externally prepared postings separately from applied ones, so the summary never overstates what was submitted (depends on T032)

### Verification

- [ ] T035 [US1] Verify the headless guard per `specs/001-external-apply-mode/quickstart.md` scenario 2: startup fails in under 5 seconds naming both settings, with no browser window
- [ ] T036 [US1] Verify the external flow per `specs/001-external-apply-mode/quickstart.md` scenario 3, confirming SC-001 and SC-002 — every tab left on an unsubmitted form, no posting recorded as `Applied`

**Checkpoint**: User Story 1 is fully functional and independently testable — this is the MVP.

---

## Phase 4: User Story 2 - Keep open tabs under control (Priority: P2)

**Goal**: Never exceed a configurable ceiling of simultaneously open assisted-fill tabs; pause when
the ceiling is reached and resume against a live tab count.

**Independent Test**: Set the ceiling to 3, run a cycle with more than three compatible external
postings, and confirm the bot pauses on the fourth instead of opening it.

### Implementation

- [X] T037 [US2] Check `CountAssistedTabs()` against `Browser:MaxOpenTabs` immediately before routing a posting to `PrepareApplicationAsync` in `LinkedinBot.Console/Program.cs`, pausing instead of opening when the tab would exceed the ceiling (depends on T026, T032)
- [X] T038 [US2] Add a `PromptUserAtTabLimit` handler to `LinkedinBot.Console/Program.cs` modelled on the existing `PromptUserToContinue`, reporting the ceiling and the live open-tab count and offering continue or stop; on continue, re-count live tabs and pause again if there is still no room (depends on T037)
- [X] T039 [US2] Handle the ceiling without a prompt in `LinkedinBot.Worker/LinkedInBotWorker.cs`: end the cycle cleanly with a recorded reason rather than blocking, matching FR-026 (depends on T026, T033)
- [X] T040 [US2] Ensure a stop from the tab-limit pause and a `Ctrl+C` interrupt both leave every assisted-fill tab open and still print the cycle summary, in `LinkedinBot.Console/Program.cs` (depends on T038)

### Verification

- [ ] T041 [US2] Verify the ceiling per `specs/001-external-apply-mode/quickstart.md` scenario 4, including the `MaxOpenTabs: 0` edge case and the continue-without-closing case

**Checkpoint**: User Stories 1 and 2 both work independently.

---

## Phase 5: User Story 3 - Choose which kinds of jobs to pursue (Priority: P3)

**Goal**: One switch selects Easy Apply only, external only, or both, with the default reproducing
today's behaviour exactly.

**Independent Test**: Run once per mode and confirm each run pursues exactly the intended category,
and that the default-mode run matches the released version.

### Implementation

- [X] T042 [US3] Confirm the `Both` branch of the loop in `LinkedinBot.Console/Program.cs` handles both posting kinds in one cycle and draws both from the shared `MaxApplicationsPerRun` counter per FR-030 (depends on T032, T037)
- [X] T043 [US3] Apply the same `Both`-mode handling and shared counter in `LinkedinBot.Worker/LinkedInBotWorker.cs` (depends on T033, T039)

### Verification

- [ ] T044 [US3] Verify all three modes per `specs/001-external-apply-mode/quickstart.md` scenarios 1, 3, and 5, confirming SC-005 against the T002 baseline

**Checkpoint**: All user stories independently functional.

---

## Phase 6: Polish & Cross-Cutting Concerns

- [X] T045 Update `CLAUDE.md` with the new configuration keys, the `ApplicationMode`/`Headless` constraint, the `ExternalApplyAppService` entry and its Transient lifetime, and the `Infra/Forms/` folder — required in the same change by the constitution's documentation rule
- [ ] T046 Verify persistence parity per `specs/001-external-apply-mode/quickstart.md` scenario 6: run the external flow once per provider (`sqlite`, `postgres`, `json`) and confirm `ExternalUrl` and `FieldsFilled` round-trip in each
- [ ] T047 Verify the container is unaffected per `specs/001-external-apply-mode/quickstart.md` scenario 7 by running `docker compose up --build` and confirming the worker still runs headless on `EasyApplyOnly`
- [ ] T048 Verify interrupt behaviour per the `specs/001-external-apply-mode/quickstart.md` interrupt section, confirming SC-008
- [X] T049 Audit Serilog levels across the new code paths in `LinkedinBot.Infra/AppServices/ExternalApplyAppService.cs` and `LinkedinBot.Infra/Forms/FormFieldFiller.cs` against constitution Principle V, confirming no resume content, credentials, or API keys are logged at any level
- [X] T050 Run `dotnet build` at the repository root and confirm it is clean with no warnings beyond those recorded in T001

---

## Dependencies & Execution Order

### Phase dependencies

- **Setup (Phase 1)**: no dependencies — start immediately
- **Foundational (Phase 2)**: depends on Setup — **blocks every user story**
- **US1 (Phase 3)**: depends on Foundational only
- **US2 (Phase 4)**: depends on Foundational + US1 (it bounds a flow that must exist first)
- **US3 (Phase 5)**: depends on Foundational + US1; touches the same host loops as US2, so run after it
- **Polish (Phase 6)**: depends on all desired stories

### User story dependencies

- **US1 (P1)**: independent once the foundation is done. Delivers the MVP alone.
- **US2 (P2)**: genuinely depends on US1 — a tab ceiling is meaningless without tabs. This is a real
  dependency, not an artefact of sequencing.
- **US3 (P3)**: the routing table is already implemented in T011; this phase confirms `Both` in the
  host loops and runs the cross-mode regression. Thin by design, because the foundation carried it.

### Critical path

```text
T001 → T003..T009 → T010 → T011 → T013 → T014 → T015 → T016 → T017 → T018 → T024
     → T025 → T026 → T027 → T028 → T029 → T030 → T032 → T036   (MVP delivered)
     → T037 → T038 → T041
     → T042 → T044 → T045 → T050
```

### Within each phase

- Types before the services that consume them
- Interface before implementation (`Infra.Interfaces` before `Infra`)
- Infra before DI registration in `Application`
- DI registration before host orchestration in `Console`/`Worker`
- Implementation before its verification task

---

## Parallel Opportunities

Genuinely independent tasks, each in a different file:

```bash
# Phase 2 — new DTO files and isolated property additions:
T003  LinkedinBot.DTO/Models/ApplicationMode.cs
T004  LinkedinBot.DTO/Models/AssistedFillResult.cs
T005  LinkedinBot.DTO/Models/ApplicationResult.cs
T006  LinkedinBot.DTO/Models/JobHistoryEntry.cs

# Phase 2 — configuration files:
T020  appsettings.json + appsettings.example.json (root)
T021  LinkedinBot.Worker/appsettings*.json
```

**Deliberately not parallel**:

- T013 and T014 both edit `LinkedInSearchAppService.cs`
- T022 and T023 both build `LinkedinBot.Console` as the EF startup project; running them concurrently
  causes a file-lock conflict on the build output
- T032, T034, T037, T038, T040, and T042 all edit `LinkedinBot.Console/Program.cs`
- Every verification task drives a real browser and must run alone

---

## Implementation Strategy

### MVP first

1. Phase 1 Setup — capture the baseline (T002 is what SC-005 is measured against; skipping it makes
   the regression claim unverifiable)
2. Phase 2 Foundational — **stop at T024** and confirm Easy Apply is untouched before building on it
3. Phase 3 US1 — external flow
4. **Stop and validate**: quickstart scenarios 2 and 3
5. Usable at this point, with the caveat that tab growth is unbounded until US2

### Incremental delivery

1. Foundation → Easy Apply unchanged, modes parseable, defect in classification fixed
2. + US1 → external postings prepared in their own tabs (MVP)
3. + US2 → safe for a long unattended run
4. + US3 → both kinds pursued in one cycle, full cross-mode regression
5. + Polish → docs, provider parity, container, logging audit

### Notes

- T013 fixes a defect that exists in `main` today: `.jobs-apply-button` is present on both posting
  kinds, so every external posting is currently classified as Easy Apply. Verify this fix against real
  search results before building the external flow on top of it.
- T017 is the highest-regression-risk task in the plan — it rewrites the working Easy Apply path.
  T024 exists specifically to catch a regression there before US1 starts.
- Commit after each task or logical group, using a GitVersion prefix (`feat:` for this feature).
