using LinkedinBot.DTO.Models;

namespace LinkedinBot.DTO.SearchPreferences;

/// <summary>
/// Create/replace body (POST and PUT). Omitted optional fields get the same defaults as the local bot's appsettings.
/// </summary>
public record SearchPreferenceInsertInfo(
    string Name,
    string Keywords,
    string? GeoId = null,
    int? Distance = null,
    string? ExperienceLevel = null,
    string? RemoteFilter = null,
    int? SalaryExpectation = null,
    int? SearchIntervalMinutes = null,
    double? CompatibilityThreshold = null,
    bool? Enabled = null);

public record SearchPreferenceInfo(
    Guid Id,
    string Name,
    string Keywords,
    string GeoId,
    int Distance,
    string ExperienceLevel,
    string RemoteFilter,
    int SalaryExpectation,
    int SearchIntervalMinutes,
    double CompatibilityThreshold,
    bool Enabled,
    DateTime CreatedAt,
    DateTime UpdatedAt)
{
    public static SearchPreferenceInfo From(SearchPreference p) => new(
        p.Id, p.Name, p.Keywords, p.GeoId, p.Distance, p.ExperienceLevel, p.RemoteFilter,
        p.SalaryExpectation, p.SearchIntervalMinutes, p.CompatibilityThreshold, p.Enabled,
        p.CreatedAt, p.UpdatedAt);
}
