namespace LinkedinBot.DTO.Models;

public class LinkedInSettings
{
    public const string SectionName = "LinkedIn";

    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
}

public class OpenAISettings
{
    public const string SectionName = "OpenAI";

    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "gpt-4o";

    /// <summary>OpenAI-compatible base URL. Empty = official OpenAI API.</summary>
    public string Endpoint { get; set; } = string.Empty;
}

public class JobSearchSettings
{
    public const string SectionName = "JobSearch";

    public string Keywords { get; set; } = string.Empty;
    public string GeoId { get; set; } = "106057199";
    public int Distance { get; set; } = 25;
    public string ExperienceLevel { get; set; } = "4";

    /// <summary>
    /// Which postings to pursue: EasyApplyOnly (default) | ExternalOnly | Both.
    /// Bound as a string and parsed at startup so an unrecognized value fails loudly instead of
    /// silently defaulting. Supersedes the former EasyApply bool.
    /// </summary>
    public string ApplicationMode { get; set; } = nameof(DTO.Models.ApplicationMode.EasyApplyOnly);

    /// <summary>
    /// When false, external tabs still open but no field is filled — useful for triage-only runs.
    /// </summary>
    public bool ExternalAssistedFill { get; set; } = true;

    public string RemoteFilter { get; set; } = "2";
    public int MaxApplicationsPerRun { get; set; } = 50;
    public int SearchIntervalMinutes { get; set; } = 5;
    public int SalaryExpectation { get; set; } = 15000;
    public int MaxFormSteps { get; set; } = 20;
    public bool InteractivePrompt { get; set; } = true;
}

public class BrowserSettings
{
    public const string SectionName = "Browser";

    public string Locale { get; set; } = "pt-BR";
    public bool Headless { get; set; } = false;
    public int SlowMo { get; set; } = 500;
    public string UserDataDir { get; set; } = "./user-data";
    public string Channel { get; set; } = "chrome";

    /// <summary>
    /// Maximum assisted-fill tabs open at once, excluding the LinkedIn working tab.
    /// Reaching it pauses the run. 0 pauses before the first external posting.
    /// </summary>
    public int MaxOpenTabs { get; set; } = 5;
}

public class DataConnectionSettings
{
    public const string SectionName = "DataConnection";

    public string Provider { get; set; } = "sqlite";
    public string ConnectionString { get; set; } = "Data Source=job-history.db";
    public string FilePath { get; set; } = string.Empty;
}

public class ResumeSettings
{
    public const string SectionName = "Resume";

    public string MarkdownPath { get; set; } = "./resume.md";

    /// <summary>PDF/DOC/DOCX resume uploaded when Easy Apply asks for one (max 2 MB). Empty = no upload.</summary>
    public string PdfPath { get; set; } = string.Empty;
}
