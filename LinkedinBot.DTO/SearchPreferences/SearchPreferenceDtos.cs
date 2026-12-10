namespace LinkedinBot.DTO.SearchPreferences;

// JSON uses the ASP.NET Core camelCase policy (constitution: no [JsonPropertyName] unless needed).

/// <summary>
/// Create/replace body (POST and PUT). Omitted optional fields get the same defaults as the local bot's
/// "JobSearch" appsettings section.
/// </summary>
public class SearchPreferenceInsertInfo
{
    public string Name { get; set; } = string.Empty;
    public string Keywords { get; set; } = string.Empty;
    public string? GeoId { get; set; }
    public int? Distance { get; set; }
    public string? ExperienceLevel { get; set; }
    public string? RemoteFilter { get; set; }
    public int? SalaryExpectation { get; set; }
    public int? SearchIntervalMinutes { get; set; }
    public double? CompatibilityThreshold { get; set; }
    public bool? Enabled { get; set; }
}

/// <summary>A search of the logged-in user. Dates are UTC.</summary>
public class SearchPreferenceInfo
{
    public long SearchPreferenceId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Keywords { get; set; } = string.Empty;
    public string GeoId { get; set; } = string.Empty;
    public int Distance { get; set; }
    public string ExperienceLevel { get; set; } = string.Empty;
    public string RemoteFilter { get; set; } = string.Empty;
    public int SalaryExpectation { get; set; }
    public int SearchIntervalMinutes { get; set; }
    public double CompatibilityThreshold { get; set; }
    public bool Enabled { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
