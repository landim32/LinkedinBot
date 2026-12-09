# Phase 0 Research: External Application Mode

All unknowns from the Technical Context are resolved below. Findings marked **⚠ Pre-existing defect**
describe behaviour already in `main` that this feature is forced to correct.

---

## R1. How to tell an Easy Apply posting from an external one

**⚠ Pre-existing defect.** `LinkedInSearchAppService.ScrapeJobDetailsAsync` currently decides with:

```csharp
var easyApplyButton = page.Locator(Selectors.EasyApplyButton);  // ".jobs-apply-button"
var isEasyApply = await easyApplyButton.CountAsync() > 0;
```

`.jobs-apply-button` is the class LinkedIn puts on the primary apply button for **both** kinds of
posting. The Easy Apply button reads *"Candidatura simplificada"*; the external one reads
*"Candidatar-se"* and carries an external-link icon. So today `IsEasyApply` is effectively "this
posting has an apply button", and every external posting is already classified as Easy Apply — then
handed to `ApplyToJobAsync`, which opens no modal and returns false.

**Decision**: Classify on the button's rendered text, with the external-link icon as corroboration:

- Contains `Candidatura simplificada` → Easy Apply
- Otherwise, apply button present (optionally with `svg[data-test-icon='link-external-small']`) →
  External
- No apply button, or `.jobs-apply-button--applied` → not pursuable

Replace the bare `IsEasyApply` bool with an `ApplyKind` enum (`EasyApply` | `External` | `None`) so
the third state is representable. Keep `IsEasyApply` as a computed convenience property so existing
call sites and stored history keep reading correctly.

**Rationale**: Text is the only signal that actually differs, and the codebase already matches pt-BR
button text this way (`Selectors.EasyApplyButtonText`).

**Alternatives considered**: Reading the job card's list-view badge — rejected, the badge is not
always rendered and the detail panel is already loaded at classification time. Probing by clicking and
observing — rejected, that has side effects on every posting.

---

## R2. Capturing the employer page in its own tab

The spec says "sempre que abrir outro site, deve abrir outra aba". The important realisation is that
**we do not open the tab — LinkedIn does.** The external apply button is an anchor with
`target="_blank"`, so Chromium creates the page itself.

**Decision**: Capture it with the context-level page event:

```csharp
var newPage = await context.RunAndWaitForPageAsync(async () => {
    await applyButton.ClickAsync();
});
await newPage.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
```

With two fallbacks:

1. **Timeout, no page appeared** → check whether the LinkedIn tab itself navigated away. If so, read
   its URL, navigate the LinkedIn tab back to the posting, and open the captured URL in a deliberate
   new tab via `context.NewPageAsync()`. This satisfies FR-010.
2. **Neither happened** → record the posting as failed, leave no orphan tab, continue.

`BrowserAppService` owns the `IBrowserContext`, so the tab APIs belong on `IBrowserAppService` rather
than leaking `IBrowserContext` across the layer boundary.

**Rationale**: `RunAndWaitForPageAsync` is the supported Playwright idiom and avoids the race between
clicking and subscribing to the event.

**Alternatives considered**: Reading the button's `href` and calling `NewPageAsync` directly —
rejected, LinkedIn routes external applies through a tracking redirect built by script, so the raw
`href` is frequently absent or wrong. Kept only as the fallback path.

---

## R3. Counting open tabs and enforcing the ceiling

**Decision**: The LinkedIn working tab is `context.Pages[0]` (established by the existing
`GetPageAsync`). Assisted-fill tabs are every other page in `context.Pages`. Count them **live** at
each check rather than maintaining a counter, so tabs the human closed automatically free budget —
this is exactly what FR-024 requires and a stored counter could not deliver.

Playwright removes closed pages from `context.Pages`, so `context.Pages.Count - 1` is self-correcting.
Guard against the human closing the LinkedIn tab by checking `page.IsClosed` and ending the cycle
cleanly (spec edge case).

**Rationale**: A live query has one source of truth. A counter would drift the moment a human closed
a tab, and the human closing tabs is the intended workflow.

**Alternatives considered**: Tracking `IPage` references in a list — still needed for identifying
*which* tabs are ours, but the count must come from the live collection.

---

## R4. Filling arbitrary employer forms without clicking buttons

**Decision**: Extract the existing filler into `Infra/Forms/FormFieldFiller.cs`, scoped to a container
`ILocator` and governed by an `InteractionPolicy`:

| Policy | Used by | Permits |
|--------|---------|---------|
| `Full` | LinkedIn Easy Apply modal | fill, select, radio-label click, **and** button activation |
| `FillOnly` | External employer pages | fill, select, radio/checkbox activation — **never** a button, submit control, or link |

The filler already handles everything an unknown site needs, because it works from generic HTML
semantics rather than LinkedIn markup: `input[type=text|tel|email|number]`, `textarea`, `select` with
placeholder detection in pt-BR/es/en, `fieldset` radio groups, `<label for>` resolution, and numeric
sanitisation for phone/salary fields. Only the container changes — the modal becomes `page.Locator("body")`.

Under `FillOnly` the filler must additionally refuse an element when:

- it is a `button`, `input[type=submit|button|image|reset]`, or `a`
- it is a `label` whose `for` target is not a radio or checkbox (a "label" can wrap an action)
- setting it would trigger navigation — verified by asserting the page URL is unchanged after each
  interaction, and stopping fill on that page if it changed

Radio and checkbox selection uses `CheckAsync()` on the input rather than `ClickAsync()` on the label
where possible, because `CheckAsync` is a no-op if already checked and targets the control directly.

**Rationale**: "Each site can be different" is satisfied by not encoding any site knowledge. The
existing logic is already generic; it was simply trapped inside a LinkedIn-specific class.

**Alternatives considered**: Sending the whole DOM to the AI and asking for a fill plan — rejected as
far more expensive per page, non-deterministic, and unable to reuse the working
`AnswerFormQuestionAsync` prompt with its salary/phone/date rules. Per-employer adapters — rejected,
explicitly out of scope.

---

## R5. Re-filling when the page navigates on its own

FR-011 requires assisted fill on every page that opens in the tab, including self-initiated redirects
(cookie walls, SSO bounces, multi-step wizards that auto-advance).

**Decision**: Subscribe to `IPage.FrameNavigated` on the main frame for the tab's lifetime up to a
configurable cap (reuse `MaxFormSteps` as the re-fill cap — it already exists and means the same
thing). Debounce: wait for `DOMContentLoaded` plus a short settle delay, then re-run the filler. The
filler already skips fields that hold a value, so re-running is naturally idempotent.

**Rationale**: Reusing the existing idempotence avoids duplicate AI calls and duplicate values.

**Alternatives considered**: Polling the URL on a timer — rejected as wasteful and racy.

---

## R6. Where to enforce the headless prohibition

FR-019 requires refusal *before any browser launches*.

**Decision**: Validate in `Application/Initializer.RegisterServices()`, which already throws
`InvalidOperationException` for a missing Postgres connection string — same precedent, same place,
and it runs during host construction, well before `BrowserAppService.InitializeAsync()`.

```
ApplicationMode is ExternalOnly or Both, and Browser:Headless is true
  -> throw with both setting names and the two ways to resolve it
```

**Rationale**: One check, both hosts, guaranteed pre-launch. Putting it in `BrowserAppService` would
be too late (Playwright already starting) and would duplicate across hosts if put in each `Program`.

**Alternatives considered**: Silently forcing `Headless = false` — rejected; the spec reads "não
aceita" as refusal, and a silent override would surprise a container deployment into launching a
browser it has no display for.

---

## R7. Recording an outcome that is not "applied"

**Decision**: Add `ApplicationStatus.PreparedExternally`. Add two nullable columns to
`JobHistoryEntry`: `ExternalUrl` (destination reached) and `FieldsFilled` (int). One additive
migration per EF provider; the JSON provider absorbs new properties with no migration.

Nullable columns keep the migration additive, so existing rows and the current `job-history.db` remain
valid without a data fix.

**Rationale**: The bot never observes a submission, so reporting `Applied` would be a false record —
and the run summary would overstate what happened.

**Alternatives considered**: Reusing `Skipped` with a reason string — rejected, it would hide external
preparations inside a bucket the user reads as "did nothing".

---

## R8. Pause mechanics at the tab ceiling

**Decision**: Reuse the established `Func<int, bool>?` callback pattern that `ApplyToJobAsync` already
uses for unrecognised form elements. Console passes a prompt (continue / stop) modelled on
`PromptUserToContinue`; Worker passes `null`, and a `null` callback at the ceiling ends the cycle
cleanly with a recorded reason (FR-026) rather than blocking forever.

On *continue*, re-count live tabs (R3) and proceed only if there is now room; if the human continued
without closing anything, pause again rather than exceeding the ceiling.

**Rationale**: The codebase already has a working idiom for "stop and ask the human", tied to the
existing `InteractivePrompt` setting. Introducing a second mechanism would fragment the UX.

**Alternatives considered**: Blocking on a semaphore until a tab closes — rejected, it gives the human
no way to stop the run and would hang the Worker.

---

## R9. Docker / Worker consequence

**Finding, not a decision.** `docker-compose.yml` pins the worker to `Browser__Headless=true`. Combined
with R6, the Worker cannot run `ExternalOnly` or `Both`. This is inherent to the user's requirement
that external mode needs a visible browser, and is recorded in the spec's Assumptions and Out of Scope.

**Action**: Worker configuration keeps `ApplicationMode = EasyApplyOnly` explicitly, so the guard never
fires in the container and the failure mode is documented rather than discovered at runtime.
