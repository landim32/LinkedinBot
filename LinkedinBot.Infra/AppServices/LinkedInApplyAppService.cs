using LinkedinBot.Domain.Services.Interfaces;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Constants;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;

namespace LinkedinBot.Infra.AppServices;

public class LinkedInApplyAppService : ILinkedInApplyAppService
{
    private readonly IChatGptService _chatGptService;
    private readonly ILogger<LinkedInApplyAppService> _logger;
    private readonly int _maxFormSteps;
    private readonly string _resumePdfPath;
    private readonly bool _saveDiagnostics;
    private bool _resumeUploaded;
    private readonly HashSet<string> _retriedQuestions = new(StringComparer.Ordinal);
    private string? _diagDir;
    private int _diagSeq;

    public LinkedInApplyAppService(
        IChatGptService chatGptService,
        IOptions<JobSearchSettings> settings,
        IOptions<ResumeSettings> resumeSettings,
        IOptions<BrowserSettings> browserSettings,
        ILogger<LinkedInApplyAppService> logger)
    {
        _saveDiagnostics = browserSettings.Value.SaveDiagnostics;
        _chatGptService = chatGptService;
        _maxFormSteps = settings.Value.MaxFormSteps;
        _resumePdfPath = string.IsNullOrWhiteSpace(resumeSettings.Value.PdfPath)
            ? string.Empty
            : Path.GetFullPath(resumeSettings.Value.PdfPath);
        _logger = logger;
    }

    public async Task<bool> ApplyToJobAsync(IPage page, JobListing job, Func<int, bool>? onUnrecognizedAction = null) =>
        (await RunApplyAsync(page, job, onUnrecognizedAction, detailed: false)).Outcome == EasyApplyOutcome.Applied;

    public Task<EasyApplyResult> TryApplyAsync(IPage page, JobListing job) =>
        RunApplyAsync(page, job, onUnrecognizedAction: null, detailed: true);

    /// <summary>
    /// The Easy Apply flow. <paramref name="detailed"/> (nobody watching) also checks that the submit was accepted,
    /// reads the unanswered questions and confirms the discard; without it the behavior is the local bot's.
    /// </summary>
    private async Task<EasyApplyResult> RunApplyAsync(
        IPage page, JobListing job, Func<int, bool>? onUnrecognizedAction, bool detailed)
    {
        StartDiagnostics(job);
        _resumeUploaded = false;
        _retriedQuestions.Clear();

        var modalOpened = false;
        var submitting = false;
        var step = 0;

        try
        {
            await SaveDiagnosticAsync(page, "before-click");

            if (!await ClickEasyApplyButtonAsync(page))
            {
                _logger.LogWarning("Could not find Easy Apply button for: {Title}", job.Title);
                return TechnicalError(discardConfirmed: true);
            }

            // Handle safety reminder dialog if it appears
            await DismissSafetyReminderAsync(page);
            await SaveDiagnosticAsync(page, "after-click");

            var modal = page.Locator(Selectors.ModalDialog).First;
            await modal.WaitForAsync(new LocatorWaitForOptions
            {
                State = WaitForSelectorState.Visible,
                Timeout = 10000
            });

            modalOpened = true;
            _logger.LogInformation("Easy Apply modal opened for: {Title}", job.Title);

            for (step = 0; step < _maxFormSteps; step++)
            {
                _logger.LogInformation("=== Form step {Step}/{Max} ===", step + 1, _maxFormSteps);

                await Task.Delay(Random.Shared.Next(1000, 2000));

                await SaveDiagnosticAsync(page, $"step{step + 1}-before-fill");
                await FillCurrentStepAsync(page, modal);
                await SaveDiagnosticAsync(page, $"step{step + 1}-after-fill");

                // Check for validation errors before attempting to advance
                if (await HasValidationErrorsAsync(modal))
                {
                    _logger.LogWarning("Validation errors detected before advancing at step {Step}", step + 1);
                }

                var action = await GetNextActionAsync(modal);
                _logger.LogInformation("Step {Step} action: {Action}", step + 1, action);

                switch (action)
                {
                    case FormAction.Submit:
                        _logger.LogInformation("Submitting application for: {Title}", job.Title);
                        submitting = true;
                        await ClickButtonByTextAsync(modal, Selectors.SubmitButtonText);
                        await Task.Delay(2000);

                        // Still on the form with validation errors: nothing was sent.
                        if (detailed && await modal.IsVisibleAsync() && (await GetValidationErrorsAsync(modal)).Count > 0)
                        {
                            submitting = false;
                            _logger.LogWarning("The form refused the submission at step {Step}.", step + 1);
                            return await GiveUpAsync(page, modal, EasyApplyOutcome.AnswersRejected, step + 1, detailed);
                        }

                        await DismissSuccessDialogAsync(page);
                        return new EasyApplyResult(EasyApplyOutcome.Applied);

                    case FormAction.Review:
                    case FormAction.Next:
                        var buttonTexts = action == FormAction.Review ? Selectors.ReviewButtonTexts : [Selectors.NextButtonText];
                        _logger.LogInformation("Clicking {Action} (step {Step})...", action, step + 1);
                        var snapshotBefore = await GetStepSnapshotAsync(modal);
                        await ClickButtonByTextAsync(modal, buttonTexts);
                        await Task.Delay(1500);

                        if (await HasValidationErrorsAsync(modal) || await IsStuckOnSameStepAsync(modal, snapshotBefore))
                        {
                            _logger.LogWarning("Validation errors found at step {Step}. Attempting to fix...", step + 1);
                            await Task.Delay(1000);
                            await SaveDiagnosticAsync(page, $"step{step + 1}-validation");
                            await FillCurrentStepAsync(page, modal);
                            await ClickButtonByTextAsync(modal, buttonTexts);
                            await Task.Delay(1500);

                            if (await HasValidationErrorsAsync(modal) || await IsStuckOnSameStepAsync(modal, snapshotBefore))
                            {
                                await SaveDiagnosticAsync(page, $"step{step + 1}-stuck");
                                _logger.LogError("Could not resolve validation errors ({Errors}). Aborting application.",
                                    string.Join("; ", await GetValidationErrorsAsync(modal)));
                                return await GiveUpAsync(page, modal, EasyApplyOutcome.AnswersRejected, step + 1, detailed);
                            }
                        }
                        break;

                    case FormAction.Unknown:
                        _logger.LogWarning("No recognized action button found at step {Step}.", step + 1);

                        if (onUnrecognizedAction is not null)
                        {
                            var shouldContinue = onUnrecognizedAction(step + 1);
                            if (shouldContinue)
                            {
                                // User resolved it manually — re-check this step
                                step--;
                                continue;
                            }

                            // User chose to stop — signal via OperationCanceledException
                            _logger.LogInformation("User requested bot shutdown.");
                            throw new OperationCanceledException("User requested stop from unrecognized action prompt.");
                        }

                        // No callback — dismiss and fail
                        return await GiveUpAsync(page, modal, EasyApplyOutcome.UnrecognizedStep, step + 1, detailed);
                }
            }

            _logger.LogWarning("Reached max form steps ({Max}).", _maxFormSteps);

            if (onUnrecognizedAction is not null)
            {
                var shouldContinue = onUnrecognizedAction(_maxFormSteps);
                if (shouldContinue)
                {
                    // User resolved it manually — restart form loop from current state
                    for (var extraStep = 0; extraStep < _maxFormSteps; extraStep++)
                    {
                        _logger.LogInformation("=== Extra form step {Step}/{Max} ===", extraStep + 1, _maxFormSteps);

                        await Task.Delay(Random.Shared.Next(1000, 2000));
                        await FillCurrentStepAsync(page, modal);

                        if (await HasValidationErrorsAsync(modal))
                            _logger.LogWarning("Validation errors detected at extra step {Step}", extraStep + 1);

                        var action = await GetNextActionAsync(modal);
                        _logger.LogInformation("Extra step {Step} action: {Action}", extraStep + 1, action);

                        switch (action)
                        {
                            case FormAction.Submit:
                                _logger.LogInformation("Submitting application for: {Title}", job.Title);
                                submitting = true;
                                await ClickButtonByTextAsync(modal, Selectors.SubmitButtonText);
                                await Task.Delay(2000);
                                await DismissSuccessDialogAsync(page);
                                return new EasyApplyResult(EasyApplyOutcome.Applied);

                            case FormAction.Review:
                                _logger.LogInformation("Clicking Review...");
                                await ClickButtonByTextAsync(modal, Selectors.ReviewButtonTexts);
                                await Task.Delay(1500);
                                break;

                            case FormAction.Next:
                                _logger.LogInformation("Clicking Next (extra step {Step})...", extraStep + 1);
                                await ClickButtonByTextAsync(modal, Selectors.NextButtonText);
                                await Task.Delay(1500);
                                break;

                            case FormAction.Unknown:
                                _logger.LogWarning("No recognized action at extra step {Step}.", extraStep + 1);
                                var continueAgain = onUnrecognizedAction(extraStep + 1);
                                if (continueAgain)
                                {
                                    extraStep--;
                                    continue;
                                }
                                _logger.LogInformation("User requested bot shutdown.");
                                throw new OperationCanceledException("User requested stop.");
                        }
                    }
                }
                else
                {
                    _logger.LogInformation("User requested bot shutdown.");
                    throw new OperationCanceledException("User requested stop from max steps prompt.");
                }
            }

            _logger.LogWarning("Aborting application after max steps.");
            return await GiveUpAsync(page, modal, EasyApplyOutcome.StepLimitReached, _maxFormSteps, detailed);
        }
        catch (OperationCanceledException)
        {
            throw; // Let it propagate — user requested stop or Ctrl+C
        }
        catch (Exception ex)
        {
            _logger.LogError(LogSafe.Of(ex), "Error during Easy Apply for: {Title}", job.Title);
            await SaveDiagnosticAsync(page, "error");

            // No form ever opened: there is nothing to discard.
            var discarded = !modalOpened;
            try
            {
                var modal = page.Locator(Selectors.ModalDialog).First;
                if (await modal.IsVisibleAsync())
                    discarded = await DismissModalAsync(page, modal, confirm: detailed);
            }
            catch
            {
                // Ignore cleanup errors
            }

            return submitting
                ? new EasyApplyResult(EasyApplyOutcome.SubmissionUnconfirmed) { Step = step + 1 }
                : TechnicalError(discarded);
        }
    }

    private static EasyApplyResult TechnicalError(bool discardConfirmed) =>
        new(EasyApplyOutcome.TechnicalError) { DiscardConfirmed = discardConfirmed };

    /// <summary>Reads what is missing (before closing the form) and discards the half-filled application.</summary>
    private async Task<EasyApplyResult> GiveUpAsync(
        IPage page, ILocator modal, EasyApplyOutcome outcome, int step, bool detailed)
    {
        IReadOnlyList<FormQuestion> questions = detailed ? await EasyApplyFormReader.ReadAsync(modal) : [];
        if (detailed)
            _logger.LogInformation("Gave up at step {Step} with {Count} unanswered question(s).", step, questions.Count);

        var discarded = await DismissModalAsync(page, modal, confirm: detailed);
        return new EasyApplyResult(outcome) { Step = step, Questions = questions, DiscardConfirmed = discarded };
    }

    // ---------- Diagnostics: saves screenshot + HTML + page info per Easy Apply step under ./debug ----------
    // Off with Browser:SaveDiagnostics=false (required by the SaaS CloudWorker: the files hold the filled form).

    private void StartDiagnostics(JobListing job)
    {
        _diagDir = null;
        if (!_saveDiagnostics)
            return;

        var slug = new string((job.Title ?? "job").Where(char.IsLetterOrDigit).Take(40).ToArray());
        // Unique suffix: two applications started in the same second never share a folder.
        _diagDir = Path.GetFullPath(Path.Combine("debug",
            $"apply-{DateTime.Now:yyyyMMdd-HHmmss}-{slug}-{Guid.NewGuid().ToString("N")[..8]}"));
        _diagSeq = 0;
        Directory.CreateDirectory(_diagDir);
        _logger.LogInformation("[diag] Saving Easy Apply diagnostics to {Dir}", _diagDir);
    }

    private async Task SaveDiagnosticAsync(IPage page, string label)
    {
        if (_diagDir is null) return;
        try
        {
            var name = Path.Combine(_diagDir, $"{++_diagSeq:00}-{label}");
            await page.ScreenshotAsync(new PageScreenshotOptions { Path = name + ".png", FullPage = false });
            await File.WriteAllTextAsync(name + ".html", await page.ContentAsync());

            var info = new System.Text.StringBuilder();
            info.AppendLine($"URL: {page.Url}");
            info.AppendLine($"Title: {await page.TitleAsync()}");
            info.AppendLine($"Open tabs: {page.Context.Pages.Count}");
            foreach (var p in page.Context.Pages) info.AppendLine($"  - {p.Url}");
            var dialogs = page.Locator("[role='dialog'], dialog, [aria-modal='true']");
            var count = await dialogs.CountAsync();
            info.AppendLine($"Dialog-like elements: {count}");
            for (var i = 0; i < count; i++)
            {
                var d = dialogs.Nth(i);
                info.AppendLine($"  [{i}] visible={await d.IsVisibleAsync()} " +
                    $"tag={await d.EvaluateAsync<string>("e => e.tagName")} " +
                    $"aria-label={await d.GetAttributeAsync("aria-label")} " +
                    $"class={await d.GetAttributeAsync("class")}");
            }
            await File.WriteAllTextAsync(name + ".txt", info.ToString());
        }
        catch (Exception ex)
        {
            _logger.LogDebug(LogSafe.Of(ex), "[diag] Could not save diagnostic '{Label}'", label);
        }
    }

    private async Task LogClickTargetAsync(ILocator target, string how)
    {
        try
        {
            var html = await target.EvaluateAsync<string>("e => e.outerHTML.substring(0, 400)");
            _logger.LogInformation("[diag] Clicking Easy Apply via {How}: {Html}", how, html);
        }
        catch { /* diagnostics only */ }
    }

    private async Task<bool> ClickEasyApplyButtonAsync(IPage page)
    {
        try
        {
            var button = page.Locator(Selectors.EasyApplyButton);
            if (await button.CountAsync() > 0 && await button.First.IsVisibleAsync())
            {
                await LogClickTargetAsync(button.First, "selector");
                await button.First.ClickAsync();
                return true;
            }

            var buttonByText = page.GetByRole(AriaRole.Button,
                new PageGetByRoleOptions { Name = Selectors.EasyApplyButtonText });
            if (await buttonByText.CountAsync() > 0)
            {
                _logger.LogInformation("[diag] {Count} button(s) match text '{Text}'",
                    await buttonByText.CountAsync(), Selectors.EasyApplyButtonText);
                await LogClickTargetAsync(buttonByText.First, "role-text fallback");
                await buttonByText.First.ClickAsync();
                return true;
            }

            return false;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(LogSafe.Of(ex), "Error clicking Easy Apply button");
            return false;
        }
    }

    private async Task FillCurrentStepAsync(IPage page, ILocator modal)
    {
        await UploadResumeIfRequestedAsync(page, modal);
        await FillTextInputsAsync(modal);
        await FillTextareasAsync(modal);
        await FillSelectsAsync(modal);
        await FillRadioGroupsAsync(modal);
    }

    private async Task FillTextInputsAsync(ILocator modal)
    {
        var inputs = modal.Locator(Selectors.FormInput);
        var count = await inputs.CountAsync();

        for (var i = 0; i < count; i++)
        {
            try
            {
                var input = inputs.Nth(i);

                if (!await input.IsVisibleAsync() || !await input.IsEditableAsync())
                    continue;

                var currentValue = await input.InputValueAsync();
                var questionText = await GetLabelForInputAsync(modal, input);
                if (string.IsNullOrWhiteSpace(questionText))
                    continue;

                var rejected = false;
                if (!string.IsNullOrWhiteSpace(currentValue))
                {
                    // Re-answer only a value the form flagged as invalid, and only once per question.
                    if (!await IsFieldInvalidAsync(input) || !_retriedQuestions.Add(questionText))
                        continue;
                    rejected = true;
                    // The value is not logged: it may come from the resume (constitution, Princípio V).
                    _logger.LogWarning("Field '{Question}' was rejected by the form. Asking again.", questionText);
                }

                var inputType = await input.GetAttributeAsync("type") ?? "text";
                var prompt = rejected
                    ? $"{questionText}\n(The form rejected the previous answer \"{currentValue}\" as invalid. " +
                      "Reply in exactly the format the question asks for. If the resume does not state it exactly, " +
                      "give your best estimate based on the information in the resume.)"
                    : questionText;
                var answer = await _chatGptService.AnswerFormQuestionAsync(prompt);

                // Sanitize: numeric/phone fields must contain only digits
                var isNumericField = inputType is "number" or "tel";
                var isPhoneByLabel = questionText.Contains("celular", StringComparison.OrdinalIgnoreCase)
                                     || questionText.Contains("telefone", StringComparison.OrdinalIgnoreCase)
                                     || questionText.Contains("phone", StringComparison.OrdinalIgnoreCase)
                                     || questionText.Contains("whatsapp", StringComparison.OrdinalIgnoreCase);

                if (isNumericField || isPhoneByLabel)
                {
                    var digitsOnly = new string(answer.Where(char.IsDigit).ToArray());
                    if (string.IsNullOrEmpty(digitsOnly))
                        digitsOnly = "0";
                    _logger.LogInformation("Kept only the digits of the answer for '{Question}'", questionText);
                    answer = digitsOnly;
                }

                await input.FillAsync(answer);

                // The answer is not logged: it comes from the resume (constitution, Princípio V).
                _logger.LogInformation("Filled input '{Question}' (type={Type})", questionText, inputType);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(LogSafe.Of(ex), "Error filling text input {Index}", i);
            }
        }
    }

    private async Task FillTextareasAsync(ILocator modal)
    {
        var textareas = modal.Locator(Selectors.FormTextarea);
        var count = await textareas.CountAsync();

        for (var i = 0; i < count; i++)
        {
            try
            {
                var textarea = textareas.Nth(i);

                if (!await textarea.IsVisibleAsync() || !await textarea.IsEditableAsync())
                    continue;

                var currentValue = await textarea.InputValueAsync();
                if (!string.IsNullOrWhiteSpace(currentValue))
                    continue;

                var questionText = await GetLabelForInputAsync(modal, textarea);
                if (string.IsNullOrWhiteSpace(questionText))
                    questionText = "Additional information or cover letter";

                var answer = await _chatGptService.AnswerFormQuestionAsync(questionText);
                await textarea.FillAsync(answer);

                _logger.LogInformation("Filled textarea '{Question}'", questionText);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(LogSafe.Of(ex), "Error filling textarea {Index}", i);
            }
        }
    }

    private async Task FillSelectsAsync(ILocator modal)
    {
        var selects = modal.Locator(Selectors.FormSelect);
        var count = await selects.CountAsync();
        _logger.LogInformation("Found {Count} select(s) to process", count);

        for (var i = 0; i < count; i++)
        {
            try
            {
                var select = selects.Nth(i);

                if (!await select.IsVisibleAsync())
                {
                    _logger.LogInformation("Select {Index} is not visible, skipping", i);
                    continue;
                }

                var questionText = await GetLabelForInputAsync(modal, select);
                _logger.LogInformation("Select {Index} label: '{Label}'", i, questionText);

                // Check if already has a valid selection (not the placeholder)
                var currentValue = await select.InputValueAsync();
                // The current value is not logged: LinkedIn pre-fills selects with personal data such as the e-mail
                // (constitution, Princípio V).
                if (!string.IsNullOrWhiteSpace(currentValue) && !IsPlaceholderOption(currentValue))
                {
                    _logger.LogInformation("Select {Index} already has a value, skipping", i);
                    continue;
                }

                // Collect option value/text pairs for reliable selection
                var optionElements = select.Locator("option");
                var optionCount = await optionElements.CountAsync();
                var optionPairs = new List<(string Value, string Text)>();

                for (var j = 0; j < optionCount; j++)
                {
                    var opt = optionElements.Nth(j);
                    var val = (await opt.GetAttributeAsync("value") ?? "").Trim();
                    var txt = (await opt.InnerTextAsync()).Trim();
                    optionPairs.Add((val, txt));
                }

                // Only the count: the option texts plus the chosen position would reveal the answer (Princípio V).
                _logger.LogInformation("Select {Index}: {Count} option(s) found", i, optionPairs.Count);

                var validPairs = optionPairs
                    .Where(p => !string.IsNullOrWhiteSpace(p.Text) && !IsPlaceholderOption(p.Text))
                    .ToList();

                if (validPairs.Count == 0)
                {
                    _logger.LogWarning("No valid options found for select {Index}", i);
                    continue;
                }

                if (string.IsNullOrWhiteSpace(questionText))
                {
                    _logger.LogWarning("No label found for select {Index}, skipping", i);
                    continue;
                }

                var validTexts = validPairs.Select(p => p.Text).ToList();
                var answer = await _chatGptService.AnswerFormQuestionAsync(questionText, validTexts);
                var bestMatchText = FindBestMatch(answer, validTexts);
                var bestMatchValue = validPairs.First(p => p.Text == bestMatchText).Value;

                // Only the position of the chosen option: the choice comes from the resume (constitution, Princípio V).
                _logger.LogInformation("Answered select '{Question}' with option {Option} of {Count}",
                    questionText, validTexts.IndexOf(bestMatchText) + 1, validTexts.Count);

                await select.SelectOptionAsync(new SelectOptionValue { Value = bestMatchValue });
                await Task.Delay(500);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(LogSafe.Of(ex), "Error filling select {Index}", i);
            }
        }
    }

    internal static bool IsPlaceholderOption(string text)
    {
        var normalized = text.Trim().ToLowerInvariant();
        return string.IsNullOrWhiteSpace(normalized)
               || normalized.Contains("selecionar")  // pt-BR
               || normalized.Contains("selecciona")   // es
               || normalized.Contains("select")        // en
               || normalized.Contains("escolha")       // pt-BR
               || normalized.Contains("choose")        // en
               || normalized.Contains("elige")         // es
               || normalized.Contains("opción")        // es
               || normalized.Contains("opção")         // pt-BR
               || normalized == "--";
    }

    private async Task FillRadioGroupsAsync(ILocator modal)
    {
        var fieldsets = modal.Locator(Selectors.FormRadioGroup);
        var count = await fieldsets.CountAsync();

        for (var i = 0; i < count; i++)
        {
            try
            {
                var fieldset = fieldsets.Nth(i);

                if (!await fieldset.IsVisibleAsync())
                    continue;

                var radios = fieldset.Locator(Selectors.FormRadioInput);
                if (await radios.CountAsync() == 0)
                    continue;

                if (await fieldset.Locator(Selectors.FormRadioChecked).CountAsync() > 0)
                    continue;

                var group = await ReadRadioGroupAsync(fieldset);

                var questionText = group.Question?.Trim().TrimEnd('*').Trim() ?? "";
                var labelTexts = group.Options ?? new List<string>();

                if (string.IsNullOrWhiteSpace(questionText) || labelTexts.Count == 0 || labelTexts.Any(string.IsNullOrWhiteSpace))
                {
                    _logger.LogWarning("Radio group {Index}: could not read the question or options (question='{Question}', options={Count})",
                        i, questionText, labelTexts.Count);
                    continue;
                }

                var answer = await _chatGptService.AnswerFormQuestionAsync(questionText, labelTexts);
                var bestMatch = FindBestMatch(answer, labelTexts);
                var index = labelTexts.IndexOf(bestMatch);
                if (index < 0)
                    continue;

                if (await SelectRadioAsync(fieldset, radios.Nth(index)))
                    _logger.LogInformation("Selected radio option {Option} of {Count} for '{Question}'", index + 1, labelTexts.Count, questionText);
                else
                    _logger.LogWarning("Could not select radio option {Option} of {Count} for '{Question}'", index + 1, labelTexts.Count, questionText);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(LogSafe.Of(ex), "Error filling radio group {Index}", i);
            }
        }
    }

    /// <summary>Question and option texts of a radio group, in both layouts.</summary>
    internal static async Task<RadioGroupInfo> ReadRadioGroupAsync(ILocator fieldset)
    {
        // Legacy layout: question in <legend>, option text in <label>.
        // New layout (2026): question in a <p> before the fieldset (and in each radio's aria-label),
        // empty <label>s, option text in a <p> next to each radio.
        var groupJson = await fieldset.EvaluateAsync<string>(@"(fs, sel) => {
            const text = el => (el?.innerText ?? '').trim();
            let question = text(fs.querySelector(sel.legacyQuestion));
            if (!question) {
                let prev = fs.previousElementSibling;
                while (prev && !text(prev)) prev = prev.previousElementSibling;
                question = text(prev);
            }
            const radios = [...fs.querySelectorAll(sel.radio)];
            if (!question && radios.length) question = (radios[0].getAttribute('aria-label') ?? '').trim();
            const options = radios.map(r => {
                const label = r.id ? fs.querySelector(sel.labelFor.replace('{0}', CSS.escape(r.id))) : null;
                let t = text(label);
                // Walk up until the container holds the option text (but not the other options).
                let el = r.parentElement;
                while (!t && el && el !== fs) {
                    if (el.querySelectorAll(sel.radio).length > 1) break;
                    t = text(el);
                    el = el.parentElement;
                }
                return t;
            });
            return JSON.stringify({ question, options });
        }", new { radio = Selectors.FormRadioInput, legacyQuestion = Selectors.FormRadioLegacyQuestion, labelFor = Selectors.LabelForFormat });
        // Returned as JSON: Playwright cannot bind the result to a private nested type.
        var group = System.Text.Json.JsonSerializer.Deserialize<RadioGroupInfo>(groupJson,
            new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new RadioGroupInfo();
        return group;
    }

    private static async Task<bool> SelectRadioAsync(ILocator fieldset, ILocator radio)
    {
        // New layout: the real <input> is visually hidden (outside the viewport) and the visible circle is its
        // (empty) <label for=...>. Click the label; if that does not check it, click the input from the page.
        var id = await radio.GetAttributeAsync("id");
        if (!string.IsNullOrEmpty(id))
        {
            var label = fieldset.Locator(string.Format(Selectors.LabelForFormat, id));
            if (await label.CountAsync() > 0)
            {
                try { await label.First.ClickAsync(new LocatorClickOptions { Timeout = 5000 }); }
                catch (Exception ex) when (ex is PlaywrightException or TimeoutException) { }
                if (await radio.IsCheckedAsync())
                    return true;
            }
        }

        await radio.EvaluateAsync("el => el.click()");
        return await radio.IsCheckedAsync();
    }

    internal sealed class RadioGroupInfo
    {
        public string? Question { get; set; }
        public List<string>? Options { get; set; }
    }

    private async Task<FormAction> GetNextActionAsync(ILocator modal)
    {
        if (await FindButtonBySpanTextAsync(modal, Selectors.SubmitButtonText) is not null)
            return FormAction.Submit;

        foreach (var reviewText in Selectors.ReviewButtonTexts)
            if (await FindButtonBySpanTextAsync(modal, reviewText) is not null)
                return FormAction.Review;

        if (await FindButtonBySpanTextAsync(modal, Selectors.NextButtonText) is not null)
            return FormAction.Next;

        return FormAction.Unknown;
    }

    private async Task ClickButtonByTextAsync(ILocator modal, params string[] buttonTexts)
    {
        foreach (var buttonText in buttonTexts)
        {
            var button = await FindButtonBySpanTextAsync(modal, buttonText);
            if (button is not null)
            {
                await button.ClickAsync();
                return;
            }
        }

        // Fallback: GetByRole
        var roleButton = modal.GetByRole(AriaRole.Button,
            new LocatorGetByRoleOptions { Name = buttonTexts[0] });
        await roleButton.First.ClickAsync();
    }

    private static async Task<ILocator?> FindButtonBySpanTextAsync(ILocator container, string text)
    {
        // Legacy layout: text inside span.artdeco-button__text
        var button = container.Locator($"button:has(span.artdeco-button__text:text-is('{text}'))");
        if (await button.CountAsync() > 0 && await button.First.IsVisibleAsync())
            return button.First;

        // Modern layout: plain <button> whose accessible name is the text
        var roleButton = container.GetByRole(AriaRole.Button,
            new LocatorGetByRoleOptions { Name = text, Exact = true });
        if (await roleButton.CountAsync() > 0 && await roleButton.First.IsVisibleAsync())
            return roleButton.First;

        return null;
    }

    /// <summary>
    /// Modern Easy Apply has no "Upload" file input in the DOM: the "Carregar currículo" button opens a
    /// native file chooser, which Playwright intercepts so the configured PDF can be supplied.
    /// </summary>
    private async Task UploadResumeIfRequestedAsync(IPage page, ILocator modal)
    {
        if (_resumeUploaded)
            return;

        var uploadButton = modal.GetByRole(AriaRole.Button,
            new LocatorGetByRoleOptions { Name = Selectors.UploadResumeButtonText });
        var fileInput = modal.Locator("input[type='file']");

        var hasButton = await uploadButton.CountAsync() > 0 && await uploadButton.First.IsVisibleAsync();
        var hasInput = await fileInput.CountAsync() > 0;
        if (!hasButton && !hasInput)
            return;

        if (string.IsNullOrEmpty(_resumePdfPath) || !File.Exists(_resumePdfPath))
        {
            _logger.LogWarning("Resume upload requested but Resume:PdfPath is not configured or file not found: '{Path}'",
                _resumePdfPath);
            return;
        }

        try
        {
            if (hasInput)
            {
                await fileInput.First.SetInputFilesAsync(_resumePdfPath);
            }
            else
            {
                var chooser = await page.RunAndWaitForFileChooserAsync(
                    async () => await uploadButton.First.ClickAsync(),
                    new PageRunAndWaitForFileChooserOptions { Timeout = 10000 });
                await chooser.SetFilesAsync(_resumePdfPath);
            }

            _resumeUploaded = true;
            _logger.LogInformation("Uploaded resume.");
            await Task.Delay(3000); // let LinkedIn process the upload
        }
        catch (Exception ex)
        {
            _logger.LogWarning(LogSafe.Of(ex), "Failed to upload resume {Path}", _resumePdfPath);
        }
    }

    /// <summary>Text of the modal (includes the "X de Y páginas" progress) used to detect a step that did not advance.</summary>
    private static async Task<string> GetStepSnapshotAsync(ILocator modal)
    {
        try { return (await modal.InnerTextAsync()).Trim(); }
        catch { return string.Empty; }
    }

    private async Task<bool> IsStuckOnSameStepAsync(ILocator modal, string snapshotBefore)
    {
        if (string.IsNullOrEmpty(snapshotBefore))
            return false;

        var now = await GetStepSnapshotAsync(modal);
        var progress = new System.Text.RegularExpressions.Regex(@"\d+\s+de\s+\d+\s+páginas");
        var before = progress.Match(snapshotBefore);
        var after = progress.Match(now);

        var stuck = before.Success && after.Success
            ? before.Value == after.Value
            : now.StartsWith(snapshotBefore, StringComparison.Ordinal); // same content, maybe plus an error line

        if (stuck)
        {
            var extra = now.Length > snapshotBefore.Length ? now[snapshotBefore.Length..].Trim() : string.Empty;
            _logger.LogWarning("Step did not advance after clicking Next. {Info}",
                string.IsNullOrEmpty(extra) ? "" : $"New text: {extra}");
        }
        return stuck;
    }

    private async Task<bool> HasValidationErrorsAsync(ILocator modal)
    {
        await Task.Delay(500);
        var errorTexts = await GetValidationErrorsAsync(modal);
        if (errorTexts.Count > 0)
            _logger.LogWarning("Validation errors: {Errors}", string.Join("; ", errorTexts));
        return errorTexts.Count > 0;
    }

    private static async Task<List<string>> GetValidationErrorsAsync(ILocator modal)
    {
        // Legacy layout uses a CSS class; the new one shows plain <p> messages ("Este campo é obrigatório").
        var errors = modal.Locator(Selectors.FormError)
            .Or(modal.GetByText(new System.Text.RegularExpressions.Regex(Selectors.FormErrorTextPattern)));
        var texts = await errors.AllInnerTextsAsync();
        return texts.Select(t => t.Trim()).Where(t => t.Length > 0).Distinct().ToList();
    }

    internal static async Task<bool> IsFieldInvalidAsync(ILocator input)
    {
        // New layout: the error is in the field's helper text (aria-describedby); legacy: aria-invalid.
        return await input.EvaluateAsync<bool>(@"(el, sel) => {
            if (el.getAttribute(sel.invalidAttribute) === 'true') return true;
            const re = new RegExp(sel.pattern);
            return (el.getAttribute(sel.describedByAttribute) ?? '').split(/\s+/).filter(Boolean)
                .some(id => re.test((document.getElementById(id)?.innerText ?? '').trim()));
        }", new
        {
            pattern = Selectors.FormErrorTextPattern,
            invalidAttribute = Selectors.FieldInvalidAttribute,
            describedByAttribute = Selectors.FieldDescribedByAttribute
        });
    }

    private async Task DismissSafetyReminderAsync(IPage page)
    {
        try
        {
            await Task.Delay(1500);

            // Try finding the "Continuar candidatura" button by span text (LinkedIn pattern)
            var continueButton = page.Locator(
                $"button:has(span:text-is('{Selectors.SafetyReminderContinueButtonText}'))");

            if (await continueButton.CountAsync() > 0 && await continueButton.First.IsVisibleAsync())
            {
                await continueButton.First.ClickAsync();
                _logger.LogInformation("Safety reminder dismissed — clicked '{Button}'",
                    Selectors.SafetyReminderContinueButtonText);
                await Task.Delay(1500);
                return;
            }

            // Fallback: GetByRole
            var roleButton = page.GetByRole(AriaRole.Button,
                new PageGetByRoleOptions { Name = Selectors.SafetyReminderContinueButtonText });

            if (await roleButton.CountAsync() > 0 && await roleButton.First.IsVisibleAsync())
            {
                await roleButton.First.ClickAsync();
                _logger.LogInformation("Safety reminder dismissed via role — clicked '{Button}'",
                    Selectors.SafetyReminderContinueButtonText);
                await Task.Delay(1500);
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(LogSafe.Of(ex), "No safety reminder dialog detected (this is normal)");
        }
    }

    private async Task DismissSuccessDialogAsync(IPage page)
    {
        try
        {
            await Task.Delay(2000);

            var dismissButton = page.GetByRole(AriaRole.Button,
                new PageGetByRoleOptions { Name = Selectors.DismissButtonText });

            if (await dismissButton.CountAsync() > 0 && await dismissButton.First.IsVisibleAsync())
            {
                await dismissButton.First.ClickAsync();
                _logger.LogInformation("Dismissed success dialog");
            }

            var closeButton = page.Locator(
                "[role='dialog'] button[aria-label='Dismiss'], [role='dialog'] button[aria-label='Dispensar'], " +
                "dialog[open] button[aria-label='Dismiss'], dialog[open] button[aria-label='Dispensar'], dialog[open] button[aria-label='Fechar']");
            if (await closeButton.CountAsync() > 0 && await closeButton.First.IsVisibleAsync())
            {
                await closeButton.First.ClickAsync();
            }
        }
        catch (Exception ex)
        {
            _logger.LogInformation(LogSafe.Of(ex), "Could not dismiss success dialog (may have auto-closed)");
        }
    }

    /// <summary>
    /// Closes the form and discards the application. With <paramref name="confirm"/>, true only when "Descartar" was
    /// clicked and no dialog stayed open; anything else may have left a draft.
    /// </summary>
    private async Task<bool> DismissModalAsync(IPage page, ILocator modal, bool confirm)
    {
        try
        {
            var dismissButton = modal.GetByRole(AriaRole.Button,
                new LocatorGetByRoleOptions { Name = Selectors.DismissButtonText });

            if (await dismissButton.CountAsync() > 0)
            {
                await dismissButton.First.ClickAsync();
            }
            else
            {
                var closeButton = modal.Locator("button[aria-label='Dismiss'], button[aria-label='Dispensar'], button[aria-label='Fechar']");
                if (await closeButton.CountAsync() > 0)
                    await closeButton.First.ClickAsync();
            }

            await Task.Delay(1000);

            var discardButton = page.GetByRole(AriaRole.Button,
                new PageGetByRoleOptions { Name = Selectors.DiscardButtonText });
            if (await discardButton.CountAsync() > 0 && await discardButton.First.IsVisibleAsync())
            {
                await discardButton.First.ClickAsync();
                _logger.LogInformation("Discarded in-progress application");

                if (!confirm)
                    return false;

                await page.Locator(Selectors.ModalDialog).First.WaitForAsync(
                    new LocatorWaitForOptions { State = WaitForSelectorState.Hidden, Timeout = 3000 });
                return true;
            }
        }
        catch (Exception ex)
        {
            _logger.LogInformation(LogSafe.Of(ex), "Error dismissing modal");
        }

        return false;
    }

    internal static async Task<string> GetLabelForInputAsync(ILocator modal, ILocator input)
    {
        try
        {
            var inputId = await input.GetAttributeAsync("id");
            if (!string.IsNullOrWhiteSpace(inputId))
            {
                var label = modal.Locator($"label[for='{inputId}']");
                if (await label.CountAsync() > 0)
                    return (await label.First.InnerTextAsync()).Trim();
            }

            var ariaLabel = await input.GetAttributeAsync("aria-label");
            if (!string.IsNullOrWhiteSpace(ariaLabel))
                return ariaLabel.Trim();

            var placeholder = await input.GetAttributeAsync("placeholder");
            if (!string.IsNullOrWhiteSpace(placeholder))
                return placeholder.Trim();

            var parentLabel = input.Locator("xpath=ancestor::div[contains(@class, 'form')]//label");
            if (await parentLabel.CountAsync() > 0)
                return (await parentLabel.First.InnerTextAsync()).Trim();
        }
        catch
        {
            // Ignore label extraction errors
        }

        return string.Empty;
    }

    private static string FindBestMatch(string answer, List<string> options)
    {
        var exact = options.FirstOrDefault(o =>
            o.Equals(answer, StringComparison.OrdinalIgnoreCase));
        if (exact is not null)
            return exact;

        var contains = options.FirstOrDefault(o =>
            o.Contains(answer, StringComparison.OrdinalIgnoreCase)
            || answer.Contains(o, StringComparison.OrdinalIgnoreCase));
        if (contains is not null)
            return contains;

        return options.First();
    }

    private static string EscapeForSelector(string text)
    {
        return text.Replace("'", "\\'");
    }

    private enum FormAction
    {
        Next,
        Review,
        Submit,
        Unknown
    }
}
