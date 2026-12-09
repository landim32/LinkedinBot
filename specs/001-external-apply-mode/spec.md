# Feature Specification: External Application Mode

**Feature Branch**: `001-external-apply-mode`
**Created**: 2026-09-04
**Status**: Draft
**Input**: User description: "Crie novos recursos para esse app: todos os recursos anteriores devem continuar funcionando; todas as novas funcionalidades devem ser configuráveis; já altere as configurações para funcionar dessa nova forma; deve ter a opção de se cadastrar apenas nas vagas que não são de 'Cadastro Simplificado'; na busca deve retirar o filtro de apenas 'Cadastro Simplificado'; para as vagas que não estão em 'Cadastro Simplificado' ao efetuar o cadastro ele vai abrir outro site; sempre que abrir outro site, deve abrir outra aba no navegador; nesse modo é obrigatório abrir o navegador (não aceita modo HEADLESS); cada site pode ser diferente, mas a IA deve tentar preencher o máximo de campos possível, sempre que uma página for aberta; não deve clicar em nenhum botão nesses sites externos; deve ter um limite de abas abertas, se atingir esse limite deve pausar a execução"

## Glossary

- **Cadastro Simplificado** — LinkedIn's "Easy Apply" flow, where the entire application is completed
  in a modal on LinkedIn itself. Referred to below as *Easy Apply* for brevity.
- **External job** — a job posting whose application is **not** Cadastro Simplificado. Applying sends
  the candidate to the employer's own career site (Gupy, Workday, Greenhouse, a company portal, etc.).
- **Assisted fill** — the bot opens an external job's application page and pre-fills as many fields as
  it can, then hands the page to the human, who reviews and submits it.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Pursue external jobs with the form pre-filled (Priority: P1) 🎯 MVP

As a job seeker, I want the bot to also pursue jobs that are **not** Cadastro Simplificado, so that I
stop losing the majority of relevant openings. For each compatible external job, the bot opens the
employer's application page in its own browser tab and fills in everything it can infer from my
resume. It never presses a button and never submits — it leaves each tab open, pre-filled, so I can
review and submit myself.

**Why this priority**: This is the entire point of the feature. Easy Apply postings are a minority of
the market; without this, the bot ignores most compatible openings. It delivers value on its own even
with no other story implemented.

**Independent Test**: Configure the bot to pursue only external jobs, run one cycle, and confirm that
(a) the search returns postings that are not Cadastro Simplificado, (b) each compatible one opens in
its own tab on the employer's site, (c) fields are populated, and (d) nothing was submitted.

**Acceptance Scenarios**:

1. **Given** the bot is configured to pursue external jobs and a compatible external posting is found,
   **When** the bot proceeds to apply, **Then** the employer's application page opens in a **new**
   browser tab, the LinkedIn tab remains open and usable, and the bot continues with the next job.
2. **Given** an external application page has loaded in its tab, **When** the bot performs assisted
   fill, **Then** every text, numeric, date, dropdown, and choice field the bot can confidently map to
   resume data is populated, and unmappable fields are left untouched.
3. **Given** an external application page is open, **When** the bot finishes filling it, **Then** no
   button, submit control, or navigation link on that page has been activated, and the application
   has **not** been submitted.
4. **Given** an external page redirects or advances to a new page inside the same tab on its own,
   **When** the new page finishes loading, **Then** the bot performs assisted fill again on it.
5. **Given** the bot is configured to pursue external jobs, **When** the browser is configured to run
   headless, **Then** the bot refuses to start and reports that a visible browser is required for
   this mode.
6. **Given** an external job is found to be incompatible with the resume, **When** the bot evaluates
   it, **Then** no tab is opened for it and it is recorded as incompatible, exactly as today.

---

### User Story 2 - Keep open tabs under control (Priority: P2)

As a job seeker, I do not want the bot to bury my machine under dozens of open tabs while I am still
working through the first few. The bot respects a configurable ceiling on how many assisted-fill tabs
may be open at once, and pauses when it reaches that ceiling so I can catch up.

**Why this priority**: Without it, a single cycle can open an unusable number of tabs and exhaust
memory. It is a safety valve on Story 1 rather than a separate capability, so it ranks below it — but
Story 1 is not comfortably usable in a real run without it.

**Independent Test**: Set the ceiling to a small number (e.g. 3), run a cycle with more than three
compatible external jobs available, and confirm the bot pauses on the fourth instead of opening it.

**Acceptance Scenarios**:

1. **Given** the open-tab ceiling is set to N, **When** the bot is about to open the tab that would
   make it exceed N, **Then** it pauses instead of opening it and reports that the ceiling was reached.
2. **Given** the bot is paused at the ceiling, **When** the human closes some assisted-fill tabs and
   tells the bot to continue, **Then** the bot re-counts the tabs actually open and resumes.
3. **Given** the bot is paused at the ceiling, **When** the human tells the bot to stop, **Then** the
   run ends cleanly, the already-open tabs are left untouched, and the cycle summary is reported.

---

### User Story 3 - Choose which kinds of jobs to pursue (Priority: P3)

As a job seeker, I want a single configuration switch that selects whether the bot pursues Easy Apply
jobs, external jobs, or both, so I can run it the old way, the new way, or both at once without
editing code.

**Why this priority**: The switch is what makes Stories 1 and 2 reachable and reversible, but the
individual modes are only valuable once the external flow exists. Ranked last because the MVP can ship
with the mode enabled and still deliver value.

**Independent Test**: Run the bot once per mode and confirm each run pursues exactly the intended
category of jobs, and that the Easy-Apply-only run behaves identically to the current released version.

**Acceptance Scenarios**:

1. **Given** the mode is set to Easy Apply only, **When** a cycle runs, **Then** the search is
   restricted to Cadastro Simplificado postings and behavior matches the current version exactly.
2. **Given** the mode is set to external only, **When** a cycle runs, **Then** the Cadastro
   Simplificado restriction is removed from the search and any Easy Apply postings that still appear
   in the results are skipped and recorded as skipped.
3. **Given** the mode is set to both, **When** a cycle runs, **Then** the Cadastro Simplificado
   restriction is removed from the search, Easy Apply postings are applied to automatically as today,
   and external postings receive assisted fill.

---

### Edge Cases

- **The Apply action opens nothing.** The employer's site fails to load, is blocked, or the posting
  has expired. The bot records the job as failed, leaves no orphan tab, and continues to the next job.
- **The Apply action navigates in place instead of opening a tab.** The bot must still end up with the
  external page in its own tab and the LinkedIn tab intact.
- **The external site demands a login or an account.** The bot fills what it can, leaves the tab open
  for the human, and does not attempt to register or authenticate.
- **The external site requires a file upload (resume attachment).** The bot cannot supply it without
  pressing a control; it leaves the upload field untouched and the tab open.
- **The external page has no recognizable fields at all** (a landing page, a job description, a
  cookie wall). The bot leaves the tab open, records that nothing was filled, and moves on.
- **A field rejects the value the bot supplies** (format validation). The bot leaves the field as the
  human can best correct it and does not retry indefinitely.
- **The human closes the LinkedIn tab** while the bot is running. The bot detects it and ends the
  cycle cleanly rather than crashing.
- **The tab ceiling is reached on the very first external job** (ceiling set to zero or one). The bot
  pauses immediately rather than opening a tab it is not allowed to open.
- **The same external job is encountered again in a later cycle.** It is not reopened.
- **A run is interrupted (Ctrl+C) with assisted-fill tabs open.** Those tabs are left open for the
  human; the bot does not close them on the way out.

## Requirements *(mandatory)*

### Functional Requirements

#### Application mode & search

- **FR-001**: The system MUST provide a configurable application mode with three values:
  *Easy Apply only*, *External only*, and *Both*. *Easy Apply only* MUST be the default so that an
  untouched configuration behaves exactly as the current version.
- **FR-002**: The system MUST apply the Cadastro Simplificado restriction to the job search **only**
  when the mode is *Easy Apply only*. In *External only* and *Both* the restriction MUST be absent
  from the search so that non-Easy-Apply postings are returned.
- **FR-003**: The system MUST classify every collected posting as Easy Apply or external before
  deciding how to pursue it.
- **FR-004**: In *External only* mode the system MUST skip Easy Apply postings and record them as
  skipped with a reason identifying the mode; it MUST NOT apply to them.
- **FR-005**: In *Both* mode the system MUST apply automatically to Easy Apply postings using the
  existing flow and MUST use assisted fill for external postings.
- **FR-006**: The system MUST evaluate resume compatibility for external postings using the same
  analysis and confidence threshold used for Easy Apply postings, **before** opening any tab. An
  incompatible external posting MUST NOT consume a tab.
- **FR-007**: The delivered configuration files MUST be updated to the new shape, including the
  configuration used by every host and every tracked `.example` variant, so the application runs in
  the new form without manual editing.

#### External application flow

- **FR-008**: When pursuing an external posting, the system MUST open the employer's application
  destination in a **new browser tab**, distinct from the tab used for LinkedIn.
- **FR-009**: The LinkedIn working tab MUST remain open and usable throughout; the bot MUST return to
  it to continue with the next posting.
- **FR-010**: If the external destination replaces the current page instead of opening a tab, the
  system MUST still end in a state where the external page occupies its own tab and LinkedIn's tab is
  intact.
- **FR-011**: On every page that opens in an assisted-fill tab — the first load and any subsequent
  navigation or redirect the site performs on its own — the system MUST attempt to fill as many
  fields as it can.
- **FR-012**: Assisted fill MUST work against sites the system has never seen before; it MUST NOT
  depend on per-employer rules or a list of supported sites.
- **FR-013**: Assisted fill MUST populate a field only when it can map it to the candidate's data
  with confidence, and MUST leave a field untouched otherwise rather than guessing.
- **FR-014**: The system MUST NOT activate any button, submit control, or navigation link on an
  external site. Setting the value of an input, textarea, dropdown, checkbox, or radio option is
  permitted; anything that submits the form or navigates away is not.
- **FR-015**: The system MUST NOT submit an external application. Completion is always the human's act.
- **FR-016**: The system MUST leave each assisted-fill tab open when it moves on, including when the
  run ends or is interrupted.
- **FR-017**: The system MUST NOT dismiss an external posting from the LinkedIn feed after assisted
  fill, since the application is not yet complete.

#### Visible browser requirement

- **FR-018**: Any mode that can process external postings (*External only*, *Both*) MUST require a
  visible browser. The system MUST refuse to start when headless operation is configured together
  with such a mode, and MUST report which two settings conflict and how to resolve it.
- **FR-019**: The refusal MUST happen at startup, before any browser is launched, LinkedIn session is
  opened, or job is processed.
- **FR-020**: *Easy Apply only* mode MUST continue to permit headless operation, so existing
  containerized runs are unaffected.

#### Open-tab budget

- **FR-021**: The system MUST provide a configurable ceiling on how many assisted-fill tabs may be
  open simultaneously.
- **FR-022**: Before opening a tab that would exceed the ceiling, the system MUST pause the run rather
  than open it.
- **FR-023**: While paused, the system MUST report that the ceiling was reached, how many tabs are
  open, and what the human can do about it.
- **FR-024**: On being told to continue, the system MUST re-count the assisted-fill tabs that are
  still actually open and use that live count, so tabs the human closed free up budget.
- **FR-025**: The human MUST be able to end the run from the pause, producing a normal cycle summary
  and leaving open tabs untouched.
- **FR-026**: In a host that cannot prompt a human, reaching the ceiling MUST end the cycle cleanly
  with a recorded reason instead of blocking forever.

#### History & outcomes

- **FR-027**: The system MUST record a distinct outcome for external postings that received assisted
  fill, expressing that the application was prepared but awaits the human — it MUST NOT be recorded
  as applied, since submission was never confirmed.
- **FR-028**: The system MUST record, for each assisted-filled posting, the external destination
  reached and how many fields were filled, so the human can triage the open tabs.
- **FR-029**: Postings already recorded MUST NOT be reprocessed in later cycles, under the same rule
  that governs Easy Apply postings today.
- **FR-030**: External postings that receive assisted fill MUST count toward the per-run application
  ceiling that already exists.

#### Backward compatibility

- **FR-031**: With the mode left at its default, every existing capability MUST behave exactly as it
  does today: search filters, compatibility analysis and its threshold, automatic Easy Apply form
  filling, the interactive pause on unrecognized elements, job dismissal, history recording, and the
  continuous run loop.
- **FR-032**: All three history storage options MUST continue to work, and MUST accommodate the new
  outcome and the new recorded details.
- **FR-033**: Both the interactive host and the headless background host MUST continue to run, with
  the background host restricted to modes that permit headless operation.
- **FR-034**: Every new behavior introduced by this feature MUST be configurable — the mode, the tab
  ceiling, and whether assisted fill runs at all.

### Key Entities

- **Application Mode** — the selector that decides which postings are pursued and how. Three values:
  Easy Apply only, External only, Both. Drives the search restriction, the per-posting decision, and
  the visible-browser requirement.
- **External Application Session** — one external posting being assisted: the originating posting, the
  destination reached, the tab holding it, how many fields were filled, and when it was opened. Lives
  as long as the tab does; never reaches a "submitted" state on its own.
- **Assisted Fill Outcome** — the per-page record of what the bot could and could not populate: fields
  filled, fields deliberately left alone, and fields it failed on. Feeds the human's triage.
- **Tab Budget** — the live count of open assisted-fill tabs measured against the configured ceiling;
  the thing that decides whether the next posting proceeds or the run pauses.
- **Job History Entry** — the existing record of a pursued posting, extended with the new
  awaiting-human outcome and the external destination.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: In *External only* mode, 100% of postings the bot opens a tab for are non-Easy-Apply,
  and no Easy Apply posting is applied to.
- **SC-002**: Across a full run of at least 20 external postings, zero applications are submitted and
  zero buttons are activated on employer sites — verified by every tab still sitting on an unsubmitted
  form at the end of the run.
- **SC-003**: The number of assisted-fill tabs open at any moment never exceeds the configured
  ceiling, across a run that encounters at least three times the ceiling in eligible postings.
- **SC-004**: On a sample of at least 10 distinct employer sites never seen before, the bot populates
  at least 70% of the visible fields that correspond to information present in the candidate's resume.
- **SC-005**: A run in the default mode produces the same outcomes as the current released version on
  the same set of postings — same jobs pursued, same jobs skipped, same records written.
- **SC-006**: Starting with a headless browser and a mode that processes external postings fails
  within 5 seconds with a message naming both conflicting settings, and never opens a browser.
- **SC-007**: Preparing an external application takes the human under 1 minute of review, versus
  filling the same form from scratch.
- **SC-008**: A run interrupted at any point leaves every assisted-fill tab open and every processed
  posting recorded, with no posting left in an ambiguous state.

## Assumptions

- **Human completes the submission.** The bot's contract for external jobs is preparation, not
  application. Nothing in this feature confirms that a job was actually applied to, which is why the
  new outcome is deliberately distinct from "applied".
- **Setting a field value is not "clicking a button".** The prohibition covers controls that submit,
  advance, or navigate. Choosing an option in a dropdown or selecting a radio option is treated as
  filling a field, because otherwise "fill as many fields as possible" would be unachievable.
- **Headless conflict fails fast rather than silently overriding.** "Não aceita modo HEADLESS" is read
  as a refusal, not as an instruction to quietly force the browser visible — a silent override would
  surprise a containerized deployment.
- **The containerized background host stays on Easy Apply only.** It runs headless by design, so it
  cannot use the external modes. This is a real limitation of the feature, not an oversight.
- **The existing compatibility threshold governs external jobs too.** No separate threshold is
  introduced; a job not worth an automatic application is not worth a tab either.
- **Candidate data comes from the existing resume source.** No new data entry surface is introduced.
- **The per-run application ceiling is shared.** External and Easy Apply postings draw from the same
  budget rather than each having their own.
- **Tabs are the human's to close.** The bot never closes an assisted-fill tab, because doing so could
  discard work the human had started.
- **Rate limiting between postings continues to apply** in all modes, to keep the account safe.

## Out of Scope

- Submitting external applications, or any automation of the final send.
- Creating accounts, logging in, or solving verification challenges on employer sites.
- Uploading resume files or attachments to external sites.
- Per-employer or per-platform custom handling (dedicated support for a named career platform).
- Tracking what happens to an external application after the human takes over.
- Running external modes in a container or any headless environment.
