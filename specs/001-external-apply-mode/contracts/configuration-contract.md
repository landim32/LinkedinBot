# Configuration Contract: External Application Mode

The configuration file is a user-facing contract. This is the exact target shape after the feature
lands, applied to **all four** tracked files:

- `appsettings.json` and `appsettings.example.json` (repository root — Console)
- `LinkedinBot.Worker/appsettings.json` and `LinkedinBot.Worker/appsettings.example.json`

Constitution Principle III forbids a new section, so the new keys join `JobSearch` and `Browser`.

---

## Changed sections

```jsonc
"JobSearch": {
  "Keywords": "(.NET OR C#) AND NOT Java",
  "GeoId": "106057199",
  "Distance": 25,
  "ExperienceLevel": "4",

  // REMOVED: "EasyApply": true   -> superseded by ApplicationMode
  "ApplicationMode": "EasyApplyOnly",   // NEW: EasyApplyOnly | ExternalOnly | Both
  "ExternalAssistedFill": true,         // NEW: fill fields on external pages

  "RemoteFilter": "2",
  "MaxApplicationsPerRun": 50,
  "SearchIntervalMinutes": 5,
  "SalaryExpectation": 15000,
  "MaxFormSteps": 20,
  "InteractivePrompt": true
},

"Browser": {
  "Locale": "pt-BR",
  "Headless": false,
  "SlowMo": 500,
  "UserDataDir": "./user-data",
  "Channel": "chrome",
  "MaxOpenTabs": 5                      // NEW: ceiling on open assisted-fill tabs
}
```

Every other section (`LinkedIn`, `OpenAI`, `DataConnection`, `Resume`, `Serilog`) is unchanged.

---

## Key semantics

| Key | Type | Default | Meaning |
|-----|------|---------|---------|
| `JobSearch:ApplicationMode` | string enum | `EasyApplyOnly` | Which postings to pursue and how. Invalid value → startup failure, never a silent default. |
| `JobSearch:ExternalAssistedFill` | bool | `true` | When `false`, external tabs still open but no field is filled — useful for triage-only runs. |
| `Browser:MaxOpenTabs` | int | `5` | Maximum simultaneously open assisted-fill tabs. Excludes the LinkedIn tab. `0` pauses before the first external posting. |

---

## Validation rules (enforced in `Application/Initializer.RegisterServices()`)

Validated at host construction, before any browser launches (FR-019):

1. `ApplicationMode` MUST parse to a known value (case-insensitive). Otherwise:
   `"JobSearch:ApplicationMode has an unrecognized value '<x>'. Valid values: EasyApplyOnly, ExternalOnly, Both."`
2. `ApplicationMode` in (`ExternalOnly`, `Both`) **and** `Browser:Headless == true` → refuse to start:
   `"JobSearch:ApplicationMode '<x>' requires a visible browser, but Browser:Headless is true. Set Browser:Headless to false, or use ApplicationMode 'EasyApplyOnly'."`
3. `Browser:MaxOpenTabs` MUST be >= 0. A negative value is a configuration error, not a synonym for
   unlimited — the feature exists to bound tabs.

This is the same place and the same mechanism as the existing Postgres connection-string check, so no
new validation pattern is introduced.

---

## Docker / Worker

`docker-compose.yml` keeps `Browser__Headless=true` for the worker. Combined with rule 2, the worker
MUST stay on `EasyApplyOnly`; the worker's `appsettings.json` states this explicitly rather than
relying on the default, so the constraint is visible where someone would change it.

External modes are not runnable in the container. This is inherent to requiring a visible browser, and
is recorded in the spec's Out of Scope.

---

## Migration for existing users

`JobSearch:EasyApply` is removed. A stale `"EasyApply": true` left in a user's own untracked
`appsettings.json` is ignored by binding (no error), and `ApplicationMode` defaults to
`EasyApplyOnly` — which is exactly what `EasyApply: true` meant. So an un-migrated config keeps
working with today's behaviour, and no user action is required unless they want the new modes.
