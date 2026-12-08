namespace LinkedinBot.DTO.Models;

/// <summary>
/// SaaS: a job search configured by a user (what the local bot reads from appsettings "JobSearch").
/// A user can have several (e.g. different keywords). Defaults match <see cref="JobSearchSettings"/>.
/// </summary>
public class SearchPreference
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }

    public string Name { get; set; } = string.Empty;
    public string Keywords { get; set; } = string.Empty;

    /// <summary>LinkedIn location id (e.g. 106057199 = Brazil).</summary>
    public string GeoId { get; set; } = "106057199";

    /// <summary>Search radius in miles (LinkedIn options: 0, 5, 10, 25, 50, 100).</summary>
    public int Distance { get; set; } = 25;

    /// <summary>LinkedIn f_E, comma separated: 1 internship, 2 entry, 3 associate, 4 mid-senior, 5 director, 6 executive.</summary>
    public string ExperienceLevel { get; set; } = "4";

    /// <summary>LinkedIn f_WT, comma separated: 1 on-site, 2 remote, 3 hybrid.</summary>
    public string RemoteFilter { get; set; } = "2";

    /// <summary>Monthly salary expectation used when filling forms.</summary>
    public int SalaryExpectation { get; set; } = 15000;

    public int SearchIntervalMinutes { get; set; } = 5;

    /// <summary>Minimum AI confidence (0–1) to apply. The local bot uses a fixed 0.6.</summary>
    public double CompatibilityThreshold { get; set; } = 0.6;

    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Cloud bot: when this search runs next (set by the dispatcher to now + interval). Null = due now.
    /// </summary>
    public DateTime? NextRunAt { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
