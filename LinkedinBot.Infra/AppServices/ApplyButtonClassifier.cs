using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Constants;

namespace LinkedinBot.Infra.AppServices;

/// <summary>A button or link of the job panel: its visible text, aria-label and whether it has LinkedIn's apply class.</summary>
internal record ApplyActionCandidate(string? Text, string? AriaLabel, bool HasApplyClass = false);

/// <summary>
/// Classifies a job by the text of its apply button (constitution, Principle IV: never only by the CSS class, which
/// LinkedIn used on both kinds). Only texts that <b>start</b> with a known apply text count, so the "Candidatura
/// simplificada" badge of a similar job card does not. A saved draft ("Continuar") is always Easy Apply, but that text is
/// generic, so it only counts on a button that also has the apply class.
/// </summary>
internal static class ApplyButtonClassifier
{
    public static ApplyKind Classify(IEnumerable<ApplyActionCandidate> actions)
    {
        var found = false;
        foreach (var action in actions)
        {
            var text = Normalize(action.Text);
            var ariaLabel = Normalize(action.AriaLabel);
            if (action.HasApplyClass && (StartsAsDraft(text) || StartsAsDraft(ariaLabel)))
                return ApplyKind.EasyApply;

            if (!StartsAsApply(text) && !StartsAsApply(ariaLabel))
                continue;

            if (Contains(text, Selectors.EasyApplyButtonText) || Contains(ariaLabel, Selectors.EasyApplyButtonText))
                return ApplyKind.EasyApply;

            found = true;
        }

        return found ? ApplyKind.External : ApplyKind.None;
    }

    private static bool StartsAsApply(string value) =>
        Selectors.ApplyActionTextPrefixes.Any(p => value.StartsWith(p, StringComparison.OrdinalIgnoreCase));

    private static bool StartsAsDraft(string value) =>
        value.StartsWith(Selectors.EasyApplyDraftTextPrefix, StringComparison.OrdinalIgnoreCase);

    private static bool Contains(string value, string part) => value.Contains(part, StringComparison.OrdinalIgnoreCase);

    /// <summary>Line breaks and repeated spaces (including non-breaking) collapsed to one space.</summary>
    private static string Normalize(string? value) =>
        string.Join(' ', (value ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
