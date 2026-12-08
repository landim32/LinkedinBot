using LinkedinBot.DTO.Models;
using LinkedinBot.DTO.SearchPreferences;

namespace LinkedinBot.Domain.Saas.Validators;

/// <summary>Validates a request and applies it to an entity (values that LinkedIn's search URL accepts).</summary>
public static class SearchPreferenceValidator
{
    public const int MaxPerUser = 10;

    private static readonly int[] Distances = [0, 5, 10, 25, 50, 100];
    private static readonly string[] ExperienceLevels = ["1", "2", "3", "4", "5", "6"];
    private static readonly string[] RemoteFilters = ["1", "2", "3"];

    public static Dictionary<string, string[]> Validate(SearchPreferenceInsertInfo r)
    {
        var errors = new Dictionary<string, string[]>();
        void Add(string field, string message) => errors[field] = [message];

        if (string.IsNullOrWhiteSpace(r.Name) || r.Name.Trim().Length > 100)
            Add(nameof(r.Name), "Required, up to 100 characters.");
        if (string.IsNullOrWhiteSpace(r.Keywords) || r.Keywords.Trim().Length > 200)
            Add(nameof(r.Keywords), "Required, up to 200 characters.");
        if (r.GeoId is not null && (r.GeoId.Length is 0 or > 20 || !r.GeoId.All(char.IsAsciiDigit)))
            Add(nameof(r.GeoId), "LinkedIn location id: digits only.");
        if (r.Distance is { } d && !Distances.Contains(d))
            Add(nameof(r.Distance), "One of: 0, 5, 10, 25, 50, 100.");
        if (r.ExperienceLevel is not null && !IsCodeList(r.ExperienceLevel, ExperienceLevels))
            Add(nameof(r.ExperienceLevel), "Comma separated codes 1-6 (1 internship ... 6 executive).");
        if (r.RemoteFilter is not null && !IsCodeList(r.RemoteFilter, RemoteFilters))
            Add(nameof(r.RemoteFilter), "Comma separated codes 1-3 (1 on-site, 2 remote, 3 hybrid).");
        if (r.SalaryExpectation is < 0 or > 10_000_000)
            Add(nameof(r.SalaryExpectation), "Between 0 and 10,000,000.");
        if (r.SearchIntervalMinutes is < 5 or > 1440)
            Add(nameof(r.SearchIntervalMinutes), "Between 5 and 1440 minutes.");
        if (r.CompatibilityThreshold is { } t && (double.IsNaN(t) || t < 0 || t > 1))
            Add(nameof(r.CompatibilityThreshold), "Between 0 and 1 (e.g. 0.6 = 60%).");

        return errors;
    }

    /// <summary>Copies the request into the entity; omitted optional fields get the defaults.</summary>
    public static void Apply(SearchPreferenceInsertInfo r, SearchPreference p)
    {
        var defaults = new SearchPreference();
        p.Name = r.Name.Trim();
        p.Keywords = r.Keywords.Trim();
        p.GeoId = r.GeoId ?? defaults.GeoId;
        p.Distance = r.Distance ?? defaults.Distance;
        p.ExperienceLevel = Normalize(r.ExperienceLevel) ?? defaults.ExperienceLevel;
        p.RemoteFilter = Normalize(r.RemoteFilter) ?? defaults.RemoteFilter;
        p.SalaryExpectation = r.SalaryExpectation ?? defaults.SalaryExpectation;
        p.SearchIntervalMinutes = r.SearchIntervalMinutes ?? defaults.SearchIntervalMinutes;
        p.CompatibilityThreshold = r.CompatibilityThreshold ?? defaults.CompatibilityThreshold;
        p.Enabled = r.Enabled ?? defaults.Enabled;
    }

    private static bool IsCodeList(string value, string[] allowed)
    {
        var codes = value.Split(',', StringSplitOptions.TrimEntries);
        return codes.Length > 0 && codes.All(allowed.Contains) && codes.Distinct().Count() == codes.Length;
    }

    // "4, 2" -> "2,4" (LinkedIn accepts any order; stored canonical).
    private static string? Normalize(string? codes) =>
        codes is null ? null : string.Join(",", codes.Split(',', StringSplitOptions.TrimEntries).Order());
}
