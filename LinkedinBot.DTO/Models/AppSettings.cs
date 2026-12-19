namespace LinkedinBot.DTO.Models;

public class LinkedInSettings
{
    public const string SectionName = "LinkedIn";

    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    /// <summary>
    /// When LinkedIn asks for an e-mail verification code, ask for it on the console (stdin), e.g. in
    /// "docker attach". Default false: wait for the verification in the browser window (original behaviour).
    /// </summary>
    public bool VerificationCodeFromConsole { get; set; } = false;
    public int VerificationCodeTimeoutMinutes { get; set; } = 15;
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
    public bool EasyApply { get; set; } = true;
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
    /// <summary>Browser profile folder. Chromium and Firefox profiles are not compatible: one folder per engine.</summary>
    public string UserDataDir { get; set; } = "./user-data/firefox";
    public string Channel { get; set; } = "chrome";
    /// <summary>Browser engine: "firefox" (default) or "chromium" (uses Channel). LinkedIn refused the e-mail
    /// verification code from headless Chromium.</summary>
    public string Engine { get; set; } = "firefox";

    /// <summary>
    /// Saves a screenshot + HTML of each Easy Apply step under ./debug (local troubleshooting). They contain the filled
    /// form, i.e. personal data: the SaaS CloudWorker requires false.
    /// </summary>
    public bool SaveDiagnostics { get; set; } = true;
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
