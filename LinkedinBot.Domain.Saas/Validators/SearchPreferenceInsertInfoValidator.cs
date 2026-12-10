using FluentValidation;
using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.DTO.SearchPreferences;

namespace LinkedinBot.Domain.Saas.Validators;

/// <summary>Input of POST/PUT api/search-preferences: values that LinkedIn's search URL accepts (skill dotnet-fluent-validation).</summary>
public class SearchPreferenceInsertInfoValidator : AbstractValidator<SearchPreferenceInsertInfo>
{
    public const int MIN_SEARCH_INTERVAL_MINUTES = 5;
    public const int MAX_SEARCH_INTERVAL_MINUTES = 1440;
    public const int MAX_SALARY_EXPECTATION = 10_000_000;

    internal static readonly int[] DISTANCES = [0, 5, 10, 25, 50, 100];
    internal static readonly string[] EXPERIENCE_LEVELS = ["1", "2", "3", "4", "5", "6"];
    internal static readonly string[] REMOTE_FILTERS = ["1", "2", "3"];

    public SearchPreferenceInsertInfoValidator()
    {
        // Stop at the first failure: a null/empty value must not reach the length check.
        RuleFor(x => x.Name)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Name is required.")
            .Must(v => v.Trim().Length <= SearchPreference.NAME_MAX_LENGTH)
            .WithMessage($"Name must have at most {SearchPreference.NAME_MAX_LENGTH} characters.");

        RuleFor(x => x.Keywords)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Keywords are required.")
            .Must(v => v.Trim().Length <= SearchPreference.KEYWORDS_MAX_LENGTH)
            .WithMessage($"Keywords must have at most {SearchPreference.KEYWORDS_MAX_LENGTH} characters.");

        RuleFor(x => x.GeoId)
            .Matches($"^[0-9]{{1,{SearchPreference.GEO_ID_MAX_LENGTH}}}$")
            .WithMessage("GeoId must be a LinkedIn location id (digits only).")
            .When(x => x.GeoId is not null);

        RuleFor(x => x.Distance)
            .Must(v => DISTANCES.Contains(v!.Value))
            .WithMessage($"Distance must be one of: {string.Join(", ", DISTANCES)}.")
            .When(x => x.Distance.HasValue);

        RuleFor(x => x.ExperienceLevel)
            .Must(v => IsCodeList(v!, EXPERIENCE_LEVELS))
            .WithMessage("ExperienceLevel must be comma separated codes 1-6 (1 internship ... 6 executive), without repeats.")
            .When(x => x.ExperienceLevel is not null);

        RuleFor(x => x.RemoteFilter)
            .Must(v => IsCodeList(v!, REMOTE_FILTERS))
            .WithMessage("RemoteFilter must be comma separated codes 1-3 (1 on-site, 2 remote, 3 hybrid), without repeats.")
            .When(x => x.RemoteFilter is not null);

        RuleFor(x => x.SalaryExpectation)
            .InclusiveBetween(0, MAX_SALARY_EXPECTATION)
            .WithMessage($"SalaryExpectation must be between 0 and {MAX_SALARY_EXPECTATION}.")
            .When(x => x.SalaryExpectation.HasValue);

        RuleFor(x => x.SearchIntervalMinutes)
            .InclusiveBetween(MIN_SEARCH_INTERVAL_MINUTES, MAX_SEARCH_INTERVAL_MINUTES)
            .WithMessage($"SearchIntervalMinutes must be between {MIN_SEARCH_INTERVAL_MINUTES} and {MAX_SEARCH_INTERVAL_MINUTES}.")
            .When(x => x.SearchIntervalMinutes.HasValue);

        RuleFor(x => x.CompatibilityThreshold)
            .Must(v => v!.Value is >= 0 and <= 1)
            .WithMessage("CompatibilityThreshold must be between 0 and 1 (e.g. 0.6 = 60%).")
            .When(x => x.CompatibilityThreshold.HasValue);
    }

    /// <summary>"2, 4" → true; empty items, unknown or repeated codes → false.</summary>
    internal static bool IsCodeList(string value, string[] allowed)
    {
        var codes = value.Split(',', StringSplitOptions.TrimEntries);
        return codes.All(allowed.Contains) && codes.Distinct().Count() == codes.Length;
    }

    /// <summary>"4, 2" → "2,4" (LinkedIn accepts any order; stored canonical).</summary>
    internal static string NormalizeCodeList(string value) =>
        string.Join(",", value.Split(',', StringSplitOptions.TrimEntries).Order(StringComparer.Ordinal));
}
