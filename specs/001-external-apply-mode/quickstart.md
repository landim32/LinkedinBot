# Quickstart: External Application Mode

How to run and verify the feature once implemented. There is no automated test suite (constitution
Principle V), so verification is a real run.

---

## Prerequisites

```bash
dotnet build                                          # must be clean, no new warnings
powershell -Command "playwright install chromium"     # if not already installed
```

`resume.md` and `appsettings.json` must exist (both gitignored — copy from the `.example` variants).

---

## 1. Verify nothing regressed (default mode)

The most important check. With `ApplicationMode` at its default the bot must behave exactly as before.

```jsonc
"JobSearch": { "ApplicationMode": "EasyApplyOnly", ... }
```

```bash
dotnet run --project LinkedinBot.Console
```

**Expect**: search URL contains `f_AL=true`; only Cadastro Simplificado postings pursued; Easy Apply
modal fills and submits as today; unrecognized elements still trigger the interactive pause; no tab
is ever opened beyond the LinkedIn one.

**Verify against `SC-005`** — same jobs pursued, same jobs skipped, same records written.

---

## 2. Verify the headless guard

```jsonc
"JobSearch": { "ApplicationMode": "ExternalOnly" },
"Browser":   { "Headless": true }
```

```bash
dotnet run --project LinkedinBot.Console
```

**Expect**: startup fails in under 5 seconds, **no browser window appears**, and the message names
both `JobSearch:ApplicationMode` and `Browser:Headless` with the two ways to fix it (`SC-006`).

---

## 3. Verify the external flow (the MVP)

```jsonc
"JobSearch": { "ApplicationMode": "ExternalOnly", "ExternalAssistedFill": true },
"Browser":   { "Headless": false, "MaxOpenTabs": 5 }
```

```bash
dotnet run --project LinkedinBot.Console
```

**Expect, per compatible external posting:**

1. Search URL has **no** `f_AL=true` — non-Easy-Apply postings appear in results.
2. Compatibility analysis runs *before* any tab opens; incompatible postings consume no tab (`FR-006`).
3. The employer site opens in **its own tab**; the LinkedIn tab stays open and is returned to.
4. Fields are populated on the employer page; logs show each field filled at `Debug`.
5. **No button is clicked and nothing is submitted** — every tab is left sitting on an unsubmitted
   form (`SC-002`).
6. Any Easy Apply posting still in results is skipped with a mode reason (`FR-004`).
7. History records `PreparedExternally` with `ExternalUrl` and `FieldsFilled` — **not** `Applied`.

**Manual check**: open the job history and confirm no external posting is recorded as `Applied`.

---

## 4. Verify the tab ceiling

```jsonc
"Browser": { "MaxOpenTabs": 3 }
```

Run with more than three compatible external postings available.

**Expect**:

- The bot opens three tabs, then **pauses before opening the fourth** (`FR-022`).
- The pause message states the ceiling, how many tabs are open, and the options.
- Close two tabs manually, choose continue → the bot re-counts **live** tabs and resumes (`FR-024`).
- Choose continue *without* closing anything → it pauses again rather than exceeding the ceiling.
- Choose stop → clean cycle summary, open tabs left untouched (`FR-025`).

Set `MaxOpenTabs: 0` and confirm it pauses before the very first external posting (spec edge case).

---

## 5. Verify combined mode

```jsonc
"JobSearch": { "ApplicationMode": "Both" }
```

**Expect**: no `f_AL` filter; Easy Apply postings applied automatically as today; external postings
get tabs and assisted fill; both counted against `MaxApplicationsPerRun` (`FR-030`).

---

## 6. Verify persistence across providers

Run step 3 once per provider and confirm the new columns are written and read back:

```jsonc
"DataConnection": { "Provider": "sqlite",   "ConnectionString": "Data Source=job-history.db" }
"DataConnection": { "Provider": "postgres", "ConnectionString": "..." }
"DataConnection": { "Provider": "json",     "FilePath": "./job-history.json" }
```

Migrations must exist for **both** EF providers, or the build is broken in disguise (constitution,
Persistence parity):

```bash
dotnet ef migrations add AddExternalApplyColumns --project LinkedinBot.Infra.Postgres \
  --startup-project LinkedinBot.Console --context JobHistoryDbContext --output-dir Data/Migrations

dotnet ef migrations add AddExternalApplyColumns --project LinkedinBot.Infra.Sqlite \
  --startup-project LinkedinBot.Console --context SqliteJobHistoryDbContext --output-dir Data/Migrations
```

---

## 7. Verify the container still works

```bash
docker compose up --build
```

**Expect**: the worker runs headless on `EasyApplyOnly` exactly as before. External modes are not
runnable in Docker by design — the guard would refuse them.

---

## Interrupt behaviour

Press `Ctrl+C` mid-run with assisted-fill tabs open.

**Expect**: cycle summary printed, every assisted-fill tab **left open**, every processed posting
recorded, nothing in an ambiguous state (`SC-008`).
