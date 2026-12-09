# Service Contracts: External Application Mode

This solution exposes no network API. Its contract surface is the set of interfaces in
`LinkedinBot.Infra.Interfaces` and `LinkedinBot.Domain` that the Console and Worker hosts consume.
Signatures below are the agreed shape; existing members are shown for context.

---

## `IBrowserAppService` (MODIFIED)

`LinkedinBot.Infra.Interfaces/AppServices/IBrowserAppService.cs`

```csharp
public interface IBrowserAppService : IAsyncDisposable
{
    Task InitializeAsync();
    Task<IPage> GetPageAsync();                    // existing: the LinkedIn working tab (Pages[0])

    // NEW
    Task<IPage> OpenTabAsync(string url);          // deliberate new tab (fallback path, research R2)
    IReadOnlyList<IPage> GetAssistedTabs();        // live: every open page except the LinkedIn tab
    int CountAssistedTabs();                       // == GetAssistedTabs().Count, computed live
    Task<IPage> CaptureNewTabAsync(Func<Task> trigger, int timeoutMs = 15000);
}
```

**Contract notes**

- `CaptureNewTabAsync` runs `trigger` and returns the page the browser opened as a result. Throws
  `TimeoutException` if no page appeared — the caller handles the same-tab-navigation fallback.
- `GetAssistedTabs` / `CountAssistedTabs` MUST read the live page collection on every call. Callers
  rely on a tab closed by the human immediately freeing budget (FR-024).
- Neither method ever closes a tab. Closing assisted tabs is the human's act (FR-016).
- `IBrowserContext` stays inside `Infra`; only `IPage` crosses the boundary, matching the existing
  documented exception in constitution Principle II.

---

## `IExternalApplyAppService` (NEW)

`LinkedinBot.Infra.Interfaces/AppServices/IExternalApplyAppService.cs`

```csharp
public interface IExternalApplyAppService
{
    Task<ExternalApplySession?> PrepareApplicationAsync(
        IPage linkedInPage,
        JobListing job,
        CancellationToken cancellationToken = default);
}
```

**Contract notes**

- Returns the session on success; `null` when no destination could be reached (caller records
  `Failed`). It never throws for an ordinary site failure — only cancellation propagates.
- **MUST NOT** activate any button, submit control, or link on the employer page (FR-014), and MUST
  NOT submit (FR-015).
- **MUST** leave the opened tab open on every path, including failure and cancellation (FR-016).
- **MUST** return `linkedInPage` to the posting URL before returning, so the caller's loop continues
  from a known state.
- Re-fills on each self-initiated navigation, capped by `JobSearch:MaxFormSteps` (research R5).
- Registered **Transient**, matching the other LinkedIn AppServices.

---

## `ILinkedInSearchAppService` (UNCHANGED SIGNATURE, CHANGED BEHAVIOUR)

```csharp
Task<List<JobListing>> CollectJobsAsync(IPage page);
Task DismissJobAsync(IPage page, string jobUrl);
```

**Behavioural contract changes**

- The `f_AL=true` search restriction is applied **only** in `EasyApplyOnly` mode (FR-002).
- Every returned `JobListing` MUST carry a correctly assigned `Kind` (`EasyApply` | `External`),
  classified from apply-button text — not from the mere presence of `.jobs-apply-button`, which is
  the pre-existing defect described in research R1.
- `DismissJobAsync` is **not** called for externally prepared postings (FR-017).

---

## `ILinkedInApplyAppService` (UNCHANGED)

```csharp
Task<bool> ApplyToJobAsync(IPage page, JobListing job, Func<int, bool>? onUnrecognizedAction = null);
```

Signature and observable behaviour are frozen. Internally it delegates field filling to
`FormFieldFiller` under the `Full` interaction policy. Any change in its outcomes is a regression
against FR-031.

---

## `IJobRoutingService` (NEW)

`LinkedinBot.Domain/Services/Interfaces/IJobRoutingService.cs`

```csharp
public interface IJobRoutingService
{
    RouteDecision Route(ApplicationMode mode, ApplyKind kind);
}

public enum RouteAction { ApplyEasy, PrepareExternal, Skip }

public readonly record struct RouteDecision(RouteAction Action, string? Reason);
```

Pure function, no I/O, no async. Registered **Transient**. Lives in `Domain` because "which postings
do we pursue" is a business rule, and both hosts must decide identically.

---

## `IJobHistoryAppService` (UNCHANGED)

The interface is untouched. All three providers continue to satisfy it identically; only the
`JobHistoryEntry` shape grows (see data-model.md), which every provider absorbs.

---

## Internal collaborator (not DI-registered)

### `FormFieldFiller` — `LinkedinBot.Infra/Forms/FormFieldFiller.cs`

```csharp
internal sealed class FormFieldFiller
{
    Task<AssistedFillResult> FillAsync(ILocator container, InteractionPolicy policy);
}

internal enum InteractionPolicy { Full, FillOnly }
```

| Policy | Permits |
|--------|---------|
| `Full` | fill, select, radio label click, **and** button activation — LinkedIn modal only |
| `FillOnly` | fill, select, radio `CheckAsync` only — **never** a button, submit input, or link |

**Checkboxes are deliberately never ticked.** The original contract permitted checkbox activation
under `FillOnly`. Implementation narrowed this: checkboxes on employer sites are overwhelmingly
consent, terms, and privacy affirmations, and ticking one on the candidate's behalf is a declaration
rather than a form fill. The filler counts them into `SkippedUnmappable` and logs how many it left,
so the human knows to look. This is stricter than FR-014 requires, never looser.

Under `FillOnly` the filler asserts the page URL is unchanged after each interaction and stops filling
that page if it changed. It is a plain collaborator constructed inside Infra, not a registered
service, so it introduces no DI lifetime risk.
