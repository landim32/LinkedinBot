using System.Diagnostics;
using System.Text.RegularExpressions;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Constants;
using Microsoft.Playwright;

namespace LinkedinBot.Infra.AppServices;

/// <summary>
/// Lists the fields of the open Easy Apply step that are empty or refused (issue #12). Field values are only tested
/// inside the page: nothing but labels, field kinds and offered options leaves it. Best effort: a failure or the time
/// limit returns what was read so far.
/// </summary>
internal static partial class EasyApplyFormReader
{
    private static readonly TimeSpan TIME_LIMIT = TimeSpan.FromSeconds(5);

    /// <summary>One selector list, so the fields come in the form's order.</summary>
    private static readonly string FIELDS = string.Join(", ",
        Selectors.FormInput, Selectors.FormTextarea, Selectors.FormSelect, Selectors.FormCheckbox, Selectors.FormRadioGroup);

    public static async Task<IReadOnlyList<FormQuestion>> ReadAsync(ILocator modal)
    {
        var questions = new List<FormQuestion>();
        var clock = Stopwatch.StartNew();

        try
        {
            var fields = modal.Locator(FIELDS);
            var count = await fields.CountAsync().WaitAsync(TIME_LIMIT);

            for (var i = 0; i < count && clock.Elapsed < TIME_LIMIT; i++)
            {
                try
                {
                    var question = await ReadFieldAsync(modal, fields.Nth(i)).WaitAsync(TIME_LIMIT - clock.Elapsed);
                    if (question is not null)
                        questions.Add(question);
                }
                catch (Exception ex) when (ex is PlaywrightException or TimeoutException)
                {
                    // One unreadable field must not hide the others.
                }
            }
        }
        catch (Exception ex) when (ex is PlaywrightException or TimeoutException or ArgumentOutOfRangeException)
        {
            // The pending job is recorded even without its questions.
        }

        return questions;
    }

    /// <summary>Null when the field is answered, hidden or has no readable question.</summary>
    private static async Task<FormQuestion?> ReadFieldAsync(ILocator modal, ILocator field)
    {
        var kind = await field.EvaluateAsync<string>(
            "el => el.tagName === 'INPUT' ? el.type : (el.tagName === 'TEXTAREA' || el.tagName === 'SELECT') ? el.tagName.toLowerCase() : 'group'");

        return kind switch
        {
            "group" => await ReadRadioAsync(field),
            "checkbox" => await ReadCheckboxAsync(modal, field),
            "select" => await ReadSelectAsync(modal, field),
            _ => await ReadTextAsync(modal, field, kind)
        };
    }

    private static async Task<FormQuestion?> ReadTextAsync(ILocator modal, ILocator input, string kind)
    {
        if (!await input.IsVisibleAsync() || !await input.IsEditableAsync())
            return null;
        if (!await input.EvaluateAsync<bool>("el => !el.value.trim()") && !await IsRefusedAsync(input))
            return null;

        var type = kind switch
        {
            "textarea" => FormFieldType.LongText,
            "number" or "tel" => FormFieldType.Number,
            _ => FormFieldType.Text
        };
        return Question(await LinkedInApplyAppService.GetLabelForInputAsync(modal, input), type);
    }

    private static async Task<FormQuestion?> ReadSelectAsync(ILocator modal, ILocator select)
    {
        if (!await select.IsVisibleAsync() || !await select.IsEnabledAsync())
            return null;

        var options = (await select.Locator(Selectors.FormSelectOption).AllInnerTextsAsync())
            .Select(o => o.Trim())
            .Where(o => !LinkedInApplyAppService.IsPlaceholderOption(o))
            .ToList();

        var value = await select.InputValueAsync();
        var unselected = string.IsNullOrWhiteSpace(value) || LinkedInApplyAppService.IsPlaceholderOption(value);
        if (!unselected && !await IsRefusedAsync(select))
            return null;

        return Question(await LinkedInApplyAppService.GetLabelForInputAsync(modal, select), FormFieldType.Select, options);
    }

    private static async Task<FormQuestion?> ReadRadioAsync(ILocator group)
    {
        if (!await group.IsVisibleAsync() || await group.Locator(Selectors.FormRadioInput).CountAsync() == 0)
            return null;
        if (await group.Locator(Selectors.FormRadioChecked).CountAsync() > 0 && !await IsRefusedAsync(group))
            return null;

        var info = await LinkedInApplyAppService.ReadRadioGroupAsync(group);
        return Question(info.Question, FormFieldType.SingleChoice, info.Options);
    }

    /// <summary>The bot never ticks checkboxes: a required or refused one is left to the user.</summary>
    private static async Task<FormQuestion?> ReadCheckboxAsync(ILocator modal, ILocator checkbox)
    {
        // The new layout hides the input and draws its label.
        var visible = await checkbox.EvaluateAsync<bool>(
            "el => el.getClientRects().length > 0 || [...el.labels].some(l => l.getClientRects().length > 0)");
        if (!visible || await checkbox.IsCheckedAsync())
            return null;

        var required = await checkbox.EvaluateAsync<bool>("el => el.required || el.getAttribute('aria-required') === 'true'");
        if (!required && !await IsRefusedAsync(checkbox))
            return null;

        return Question(await LinkedInApplyAppService.GetLabelForInputAsync(modal, checkbox), FormFieldType.Unknown);
    }

    private static async Task<bool> IsRefusedAsync(ILocator field) =>
        await LinkedInApplyAppService.IsFieldInvalidAsync(field)
        || await field.EvaluateAsync<bool>(
            "(el, sel) => !!el.closest(sel.container)?.querySelector(sel.error)",
            new { container = Selectors.FormFieldContainer, error = Selectors.FormError });

    /// <summary>
    /// Drops texts that are the user's own data: LinkedIn lists the account's e-mails and uploaded resume files as
    /// options.
    /// </summary>
    private static FormQuestion? Question(string? text, FormFieldType type, IEnumerable<string>? options = null)
    {
        var question = text?.Trim().TrimEnd('*').Trim();
        if (string.IsNullOrWhiteSpace(question) || PersonalData().IsMatch(question))
            return null;

        var offered = options?.Where(o => !string.IsNullOrWhiteSpace(o) && !PersonalData().IsMatch(o)).ToList();
        return new FormQuestion(question, type, offered ?? []);
    }

    /// <summary>An e-mail address or a document file name.</summary>
    [GeneratedRegex(@"\S+@\S+\.\S+|\.(pdf|docx?|odt|rtf)\b", RegexOptions.IgnoreCase)]
    private static partial Regex PersonalData();
}
