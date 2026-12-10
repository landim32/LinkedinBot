namespace LinkedinBot.Domain.Saas.Models;

/// <summary>
/// SaaS: a job search configured by a user (table saas.search_preferences). It replaces, per user, what the local
/// bot reads from the "JobSearch" appsettings section (which stays unchanged). A user can have up to
/// <see cref="MAX_PER_USER"/> searches; the defaults match the local bot's JobSearchSettings.
/// </summary>
public class SearchPreference
{
    public const int MAX_PER_USER = 10;

    public const int NAME_MAX_LENGTH = 100;
    public const int KEYWORDS_MAX_LENGTH = 200;
    public const int GEO_ID_MAX_LENGTH = 20;
    public const int EXPERIENCE_LEVEL_MAX_LENGTH = 20;
    public const int REMOTE_FILTER_MAX_LENGTH = 10;

    public const string DEFAULT_GEO_ID = "106057199";
    public const int DEFAULT_DISTANCE = 25;
    public const string DEFAULT_EXPERIENCE_LEVEL = "4";
    public const string DEFAULT_REMOTE_FILTER = "2";
    public const int DEFAULT_SALARY_EXPECTATION = 15000;
    public const int DEFAULT_SEARCH_INTERVAL_MINUTES = 5;
    public const double DEFAULT_COMPATIBILITY_THRESHOLD = 0.6;

    public long SearchPreferenceId { get; set; }
    public long UserId { get; set; }

    public string Name { get; set; } = string.Empty;
    public string Keywords { get; set; } = string.Empty;

    /// <summary>LinkedIn location id (e.g. 106057199 = Brazil).</summary>
    public string GeoId { get; set; } = DEFAULT_GEO_ID;

    /// <summary>Search radius in miles (LinkedIn options: 0, 5, 10, 25, 50, 100).</summary>
    public int Distance { get; set; } = DEFAULT_DISTANCE;

    /// <summary>LinkedIn f_E, comma separated: 1 internship, 2 entry, 3 associate, 4 mid-senior, 5 director, 6 executive.</summary>
    public string ExperienceLevel { get; set; } = DEFAULT_EXPERIENCE_LEVEL;

    /// <summary>LinkedIn f_WT, comma separated: 1 on-site, 2 remote, 3 hybrid.</summary>
    public string RemoteFilter { get; set; } = DEFAULT_REMOTE_FILTER;

    /// <summary>Monthly salary expectation used when filling forms.</summary>
    public int SalaryExpectation { get; set; } = DEFAULT_SALARY_EXPECTATION;

    public int SearchIntervalMinutes { get; set; } = DEFAULT_SEARCH_INTERVAL_MINUTES;

    /// <summary>Minimum AI confidence (0–1) to apply. The local bot uses a fixed 0.6.</summary>
    public double CompatibilityThreshold { get; set; } = DEFAULT_COMPATIBILITY_THRESHOLD;

    public bool Enabled { get; set; } = true;

    /// <summary>Cloud bot: when this search runs next (set by the dispatcher to now + interval). Null = due now.</summary>
    public DateTime? NextRunAt { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
