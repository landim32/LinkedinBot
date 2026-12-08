namespace LinkedinBot.DTO.Models;

/// <summary>SaaS cloud bot browsers (LinkedinBot.CloudWorker): one shared Chromium, one isolated context per run.</summary>
public class CloudBrowserSettings
{
    public const string SectionName = "CloudBrowser";

    /// <summary>Browser contexts open at the same time in this worker instance (memory bound). Extra runs wait.</summary>
    public int MaxConcurrentContexts { get; set; } = 2;

    public bool Headless { get; set; } = true;

    /// <summary>"chromium" (bundled with Playwright, used in Docker) or "chrome".</summary>
    public string Channel { get; set; } = "chromium";

    public string Locale { get; set; } = "pt-BR";
    public string TimezoneId { get; set; } = "America/Sao_Paulo";

    /// <summary>Default timeout of every Playwright action/navigation in a context.</summary>
    public int ActionTimeoutSeconds { get; set; } = 30;

    /// <summary>A context open longer than this is considered stuck and force-closed by the watchdog.</summary>
    public int MaxContextMinutes { get; set; } = 40;

    /// <summary>Most Easy Apply applications per run (the local bot's JobSearch:MaxApplicationsPerRun).</summary>
    public int MaxApplicationsPerRun { get; set; } = 10;

    /// <summary>Most form steps per application (the local bot's JobSearch:MaxFormSteps).</summary>
    public int MaxFormSteps { get; set; } = 20;
}
