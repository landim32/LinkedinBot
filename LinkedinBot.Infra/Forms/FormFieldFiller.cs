using LinkedinBot.Domain.Services.Interfaces;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Constants;
using Microsoft.Extensions.Logging;
using Microsoft.Playwright;

namespace LinkedinBot.Infra.Forms;

/// <summary>
/// What the filler is allowed to do inside a container.
/// </summary>
internal enum InteractionPolicy
{
    /// <summary>LinkedIn's own modal: fill fields and activate buttons.</summary>
    Full,

    /// <summary>
    /// Employer career sites: set field values only. Never activate a button, submit control, or
    /// link, and never cause navigation.
    /// </summary>
    FillOnly
}

/// <summary>
/// Fills form fields inside an arbitrary container using AI-generated answers.
/// Works from generic HTML semantics, never from site-specific markup, so the same code serves
/// LinkedIn's Easy Apply modal and employer career sites the bot has never seen.
/// </summary>
internal sealed class FormFieldFiller
{
    private readonly IChatGptService _chatGptService;
    private readonly ILogger _logger;

    public FormFieldFiller(IChatGptService chatGptService, ILogger logger)
    {
        _chatGptService = chatGptService;
        _logger = logger;
    }

    public async Task<AssistedFillResult> FillAsync(ILocator container, InteractionPolicy policy)
    {
        var result = new AssistedFillResult();
        var guard = await NavigationGuard.CreateAsync(container, policy);

        await FillTextInputsAsync(container, policy, result, guard);
        if (guard.Tripped) return result;

        await FillTextareasAsync(container, policy, result, guard);
        if (guard.Tripped) return result;

        await FillSelectsAsync(container, policy, result, guard);
        if (guard.Tripped) return result;

        await FillRadioGroupsAsync(container, policy, result, guard);

        if (policy == InteractionPolicy.FillOnly)
            result.SkippedUnmappable += await CountUntouchedCheckboxesAsync(container);

        return result;
    }

    // ---------------------------------------------------------------- text inputs

    private async Task FillTextInputsAsync(
        ILocator container, InteractionPolicy policy, AssistedFillResult result, NavigationGuard guard)
    {
        var selector = policy == InteractionPolicy.Full
            ? Selectors.FormInput
            : Selectors.ExternalForm.TextInput;

        var inputs = container.Locator(selector);
        var count = await inputs.CountAsync();

        for (var i = 0; i < count; i++)
        {
            try
            {
                var input = inputs.Nth(i);

                if (!await input.IsVisibleAsync() || !await input.IsEditableAsync())
                    continue;

                if (policy == InteractionPolicy.FillOnly && await IsForbiddenAsync(input))
                {
                    result.BlockedByPolicy++;
                    continue;
                }

                var currentValue = await input.InputValueAsync();
                if (!string.IsNullOrWhiteSpace(currentValue))
                    continue;

                var questionText = await GetLabelForInputAsync(container, input);
                if (string.IsNullOrWhiteSpace(questionText))
                {
                    result.SkippedUnmappable++;
                    continue;
                }

                var inputType = await input.GetAttributeAsync("type") ?? "text";
                var answer = await _chatGptService.AnswerFormQuestionAsync(questionText);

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
                    _logger.LogDebug("Sanitized a numeric/phone answer to digits only ({Length} digit(s))", digitsOnly.Length);
                    answer = digitsOnly;
                }

                await input.FillAsync(answer);
                result.Filled++;

                // The answer is derived from the candidate's resume, so the value itself is never
                // logged (constitution Principle V).
                _logger.LogInformation("Filled input '{Question}' (type={Type}, {Length} char(s))",
                    questionText, inputType, answer.Length);

                if (await guard.TrippedAsync()) return;
            }
            catch (Exception ex)
            {
                result.Failed++;
                _logger.LogWarning(ex, "Error filling text input {Index}", i);
            }
        }
    }

    // ---------------------------------------------------------------- textareas

    private async Task FillTextareasAsync(
        ILocator container, InteractionPolicy policy, AssistedFillResult result, NavigationGuard guard)
    {
        var selector = policy == InteractionPolicy.Full
            ? Selectors.FormTextarea
            : Selectors.ExternalForm.Textarea;

        var textareas = container.Locator(selector);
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

                var questionText = await GetLabelForInputAsync(container, textarea);
                if (string.IsNullOrWhiteSpace(questionText))
                    questionText = "Additional information or cover letter";

                var answer = await _chatGptService.AnswerFormQuestionAsync(questionText);
                await textarea.FillAsync(answer);
                result.Filled++;

                _logger.LogInformation("Filled textarea '{Question}'", questionText);

                if (await guard.TrippedAsync()) return;
            }
            catch (Exception ex)
            {
                result.Failed++;
                _logger.LogWarning(ex, "Error filling textarea {Index}", i);
            }
        }
    }

    // ---------------------------------------------------------------- selects

    private async Task FillSelectsAsync(
        ILocator container, InteractionPolicy policy, AssistedFillResult result, NavigationGuard guard)
    {
        var selector = policy == InteractionPolicy.Full
            ? Selectors.FormSelect
            : Selectors.ExternalForm.Select;

        var selects = container.Locator(selector);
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

                var questionText = await GetLabelForInputAsync(container, select);
                _logger.LogInformation("Select {Index} label: '{Label}'", i, questionText);

                // Check if already has a valid selection (not the placeholder)
                var currentValue = await select.InputValueAsync();
                _logger.LogInformation("Select {Index} current value attribute: '{Value}'", i, currentValue?.Trim());
                if (!string.IsNullOrWhiteSpace(currentValue) && !IsPlaceholderOption(currentValue))
                {
                    _logger.LogInformation("Select already has valid value: '{Value}', skipping", currentValue.Trim());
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

                _logger.LogInformation("Select options found: [{Options}]",
                    string.Join(", ", optionPairs.Select(p => $"{p.Text} (value={p.Value})")));

                var validPairs = optionPairs
                    .Where(p => !string.IsNullOrWhiteSpace(p.Text) && !IsPlaceholderOption(p.Text))
                    .ToList();

                if (validPairs.Count == 0)
                {
                    result.SkippedUnmappable++;
                    _logger.LogWarning("No valid options found for select {Index}", i);
                    continue;
                }

                if (string.IsNullOrWhiteSpace(questionText))
                {
                    result.SkippedUnmappable++;
                    _logger.LogWarning("No label found for select {Index}, skipping", i);
                    continue;
                }

                var validTexts = validPairs.Select(p => p.Text).ToList();
                var answer = await _chatGptService.AnswerFormQuestionAsync(questionText, validTexts);
                var bestMatchText = FindBestMatch(answer, validTexts);
                var bestMatchValue = validPairs.First(p => p.Text == bestMatchText).Value;

                // Option texts come from the site's own enumeration, not from the resume, so the
                // selected option is safe to log; the raw model answer is not.
                _logger.LogInformation("Select '{Question}' → matched option '{Match}' (value: '{Value}')",
                    questionText, bestMatchText, bestMatchValue);

                await select.SelectOptionAsync(new SelectOptionValue { Value = bestMatchValue });
                result.Filled++;
                await Task.Delay(500);

                if (await guard.TrippedAsync()) return;
            }
            catch (Exception ex)
            {
                result.Failed++;
                _logger.LogWarning(ex, "Error filling select {Index}", i);
            }
        }
    }

    // ---------------------------------------------------------------- radio groups

    private async Task FillRadioGroupsAsync(
        ILocator container, InteractionPolicy policy, AssistedFillResult result, NavigationGuard guard)
    {
        var selector = policy == InteractionPolicy.Full
            ? Selectors.FormFieldset
            : Selectors.ExternalForm.FieldGroup;

        var fieldsets = container.Locator(selector);
        var count = await fieldsets.CountAsync();

        for (var i = 0; i < count; i++)
        {
            try
            {
                var fieldset = fieldsets.Nth(i);

                if (!await fieldset.IsVisibleAsync())
                    continue;

                var radios = fieldset.Locator("input[type='radio']");
                if (await radios.CountAsync() == 0)
                    continue;

                var checkedRadio = fieldset.Locator("input[type='radio']:checked");
                if (await checkedRadio.CountAsync() > 0)
                    continue;

                var legend = fieldset.Locator("legend, span.fb-dash-form-element__label");
                var questionText = await legend.CountAsync() > 0
                    ? await legend.First.InnerTextAsync()
                    : "";

                if (string.IsNullOrWhiteSpace(questionText))
                {
                    result.SkippedUnmappable++;
                    continue;
                }

                var labels = fieldset.Locator("label");
                var labelTexts = (await labels.AllInnerTextsAsync()).ToList();

                if (labelTexts.Count == 0)
                {
                    result.SkippedUnmappable++;
                    continue;
                }

                var answer = await _chatGptService.AnswerFormQuestionAsync(questionText, labelTexts);
                var bestMatch = FindBestMatch(answer, labelTexts);

                if (policy == InteractionPolicy.FillOnly)
                {
                    // Target the control directly rather than clicking a label, which could wrap
                    // an action element on an unknown site.
                    var index = labelTexts.FindIndex(t => t == bestMatch);
                    if (index >= 0 && index < await radios.CountAsync())
                    {
                        await radios.Nth(index).CheckAsync();
                        result.Filled++;
                        _logger.LogInformation("Checked radio '{Answer}' for '{Question}'", bestMatch, questionText);
                    }
                    else
                    {
                        result.SkippedUnmappable++;
                    }

                    if (await guard.TrippedAsync()) return;
                    continue;
                }

                var targetLabel = fieldset.Locator($"label:has-text('{EscapeForSelector(bestMatch)}')");
                if (await targetLabel.CountAsync() > 0)
                {
                    await targetLabel.First.ClickAsync();
                    result.Filled++;
                    _logger.LogInformation("Selected radio '{Answer}' for '{Question}'", bestMatch, questionText);
                }
            }
            catch (Exception ex)
            {
                result.Failed++;
                _logger.LogWarning(ex, "Error filling radio group {Index}", i);
            }
        }
    }

    // ---------------------------------------------------------------- checkboxes

    /// <summary>
    /// Checkboxes on employer sites are overwhelmingly consent, terms, and privacy affirmations.
    /// Ticking one on the candidate's behalf is a declaration, not a form fill, so the bot leaves
    /// every checkbox untouched and reports them so the human knows to look.
    /// </summary>
    private async Task<int> CountUntouchedCheckboxesAsync(ILocator container)
    {
        try
        {
            var boxes = container.Locator(Selectors.ExternalForm.Checkbox);
            var count = await boxes.CountAsync();
            if (count > 0)
                _logger.LogInformation("Left {Count} checkbox(es) untouched — consent is the candidate's to give", count);
            return count;
        }
        catch
        {
            return 0;
        }
    }

    // ---------------------------------------------------------------- helpers

    private static async Task<bool> IsForbiddenAsync(ILocator element)
    {
        try
        {
            return await element.EvaluateAsync<bool>(
                $"el => el.matches(\"{Selectors.ExternalForm.ForbiddenToActivate}\")");
        }
        catch
        {
            // If we cannot prove it is safe, treat it as forbidden.
            return true;
        }
    }

    private static async Task<string> GetLabelForInputAsync(ILocator container, ILocator input)
    {
        try
        {
            var inputId = await input.GetAttributeAsync("id");
            if (!string.IsNullOrWhiteSpace(inputId))
            {
                var label = container.Locator($"label[for='{inputId}']");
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

    internal static string FindBestMatch(string answer, List<string> options)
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

    /// <summary>
    /// Under FillOnly, detects that the page navigated away mid-fill. Filling must stop immediately
    /// if it does, because the DOM the remaining locators point at no longer exists.
    /// </summary>
    private sealed class NavigationGuard
    {
        private readonly IPage? _page;
        private readonly string _initialUrl;

        private NavigationGuard(IPage? page, string initialUrl)
        {
            _page = page;
            _initialUrl = initialUrl;
        }

        public bool Tripped { get; private set; }

        public static Task<NavigationGuard> CreateAsync(ILocator container, InteractionPolicy policy)
        {
            if (policy != InteractionPolicy.FillOnly)
                return Task.FromResult(new NavigationGuard(null, string.Empty));

            var page = container.Page;
            return Task.FromResult(new NavigationGuard(page, page.Url));
        }

        public async Task<bool> TrippedAsync()
        {
            if (_page is null || Tripped)
                return Tripped;

            await Task.Yield();

            if (!string.Equals(_page.Url, _initialUrl, StringComparison.Ordinal))
                Tripped = true;

            return Tripped;
        }
    }
}
