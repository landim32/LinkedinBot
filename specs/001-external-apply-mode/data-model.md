# Phase 1 Data Model: External Application Mode

All types live in `LinkedinBot.DTO/Models/` unless noted. `DTO` has no dependencies, per constitution
Principle I.

---

## Enums

### `ApplicationMode` (NEW — `Models/ApplicationMode.cs`)

| Value | Search filter `f_AL` | Easy Apply postings | External postings | Headless allowed |
|-------|----------------------|---------------------|-------------------|------------------|
| `EasyApplyOnly` *(default)* | applied | applied automatically | skipped | yes |
| `ExternalOnly` | **not** applied | skipped, recorded | assisted fill | **no** |
| `Both` | **not** applied | applied automatically | assisted fill | **no** |

Bound from configuration as a string; invalid values fail fast at startup rather than silently
defaulting, so a typo cannot quietly disable external mode.

### `ApplyKind` (NEW — on `JobListing`)

`None` | `EasyApply` | `External`

Replaces the ambiguous two-state `IsEasyApply` bool. `None` covers postings with no pursuable apply
button or already applied — a state the bool could not express.

### `ApplicationStatus` (MODIFIED — `Models/ApplicationResult.cs`)

```
Applied, Skipped, Failed, Incompatible, PreparedExternally   // <- new member appended
```

Appended last so existing persisted integer values keep their meaning. `PreparedExternally` means the
employer page was opened and filled, and the human must submit — it is deliberately **not** `Applied`.

---

## Modified entities

### `JobListing`

| Field | Change | Notes |
|-------|--------|-------|
| `IsEasyApply` | bool → computed | `=> Kind == ApplyKind.EasyApply`; kept so existing call sites compile |
| `Kind` | **NEW** `ApplyKind` | set during scraping from apply-button text (research R1) |
| `ExternalApplyUrl` | **NEW** `string?` | destination captured after the tab opens; null until then |

**Validation**: `Kind` must be assigned during scraping; a posting left at `None` is never pursued.

### `JobHistoryEntry`

| Field | Change | Notes |
|-------|--------|-------|
| `ExternalUrl` | **NEW** `string?` | employer destination reached; null for Easy Apply rows |
| `FieldsFilled` | **NEW** `int?` | count of fields populated; null for Easy Apply rows |

Both nullable so the migration is purely additive and existing rows stay valid with no data fix.
`Status` continues to store the enum name as string, so `PreparedExternally` needs no schema change
beyond these two columns.

**Persistence parity**: one additive migration each for `Infra.Postgres` (`JobHistoryDbContext`) and
`Infra.Sqlite` (`SqliteJobHistoryDbContext`). `Infra.Json` absorbs the new properties automatically.

### `JobSearchSettings`

| Field | Change | Default | Notes |
|-------|--------|---------|-------|
| `EasyApply` | **REMOVED** | — | superseded by `ApplicationMode`; its only use was the `f_AL` filter |
| `ApplicationMode` | **NEW** `string` | `"EasyApplyOnly"` | parsed to the enum; default preserves today's behaviour |
| `ExternalAssistedFill` | **NEW** `bool` | `true` | when false, tabs still open but no filling occurs |

### `BrowserSettings`

| Field | Change | Default | Notes |
|-------|--------|---------|-------|
| `MaxOpenTabs` | **NEW** `int` | `5` | ceiling on simultaneously open assisted-fill tabs; excludes the LinkedIn tab |

`MaxOpenTabs` sits in `Browser` rather than `JobSearch` because it constrains the browser, and
constitution Principle III forbids inventing a new section for it.

---

## New entities

### `ExternalApplySession` (NEW — `Models/ExternalApplySession.cs`)

One external posting being assisted. Lives in memory for the run; not persisted (its durable residue
is the `JobHistoryEntry`).

| Field | Type | Notes |
|-------|------|-------|
| `Job` | `JobListing` | originating posting |
| `DestinationUrl` | `string` | URL first reached in the tab |
| `OpenedAt` | `DateTime` | for the run summary |
| `Fill` | `AssistedFillResult` | accumulated across every page filled in this tab |
| `PagesFilled` | `int` | counts self-initiated navigations re-filled (capped by `MaxFormSteps`) |

**State transitions**: `Opening → Open → Filled → Abandoned(human owns it)`. There is deliberately no
`Submitted` state — the bot can never observe one.

### `AssistedFillResult` (NEW — `Models/AssistedFillResult.cs`)

Per-page outcome of the filler, summed into the session.

| Field | Type | Notes |
|-------|------|-------|
| `Filled` | `int` | fields successfully populated |
| `SkippedUnmappable` | `int` | deliberately left alone (FR-013) — not a failure |
| `Failed` | `int` | attempted and rejected (validation, non-editable) |
| `BlockedByPolicy` | `int` | refused because activating them was forbidden (FR-014) |

`SkippedUnmappable` and `BlockedByPolicy` are separated because the first is correct behaviour and the
second is the safety rule working — collapsing them would hide whether the no-click guarantee held.

---

## Domain rule

### `JobRoutingService` (NEW — `LinkedinBot.Domain/Services/`)

Pure decision function, no I/O, so the rule is testable and identical in Console and Worker:

```
Route(ApplicationMode mode, ApplyKind kind) -> RouteDecision
```

| Mode | `EasyApply` | `External` | `None` |
|------|-------------|------------|--------|
| `EasyApplyOnly` | `ApplyEasy` | `Skip("external posting; mode is EasyApplyOnly")` | `Skip` |
| `ExternalOnly` | `Skip("Easy Apply posting; mode is ExternalOnly")` | `PrepareExternal` | `Skip` |
| `Both` | `ApplyEasy` | `PrepareExternal` | `Skip` |

Lives in `Domain` because it is a business rule about which jobs to pursue, not infrastructure.
Compatibility analysis still runs **before** routing, so an incompatible posting never reaches this
table and never consumes a tab (FR-006).
