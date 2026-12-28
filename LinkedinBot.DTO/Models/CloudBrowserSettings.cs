namespace LinkedinBot.DTO.Models;

/// <summary>
/// SaaS cloud bot browsers (LinkedinBot.CloudWorker, section "CloudBrowser"): one shared Chromium per instance and one
/// new, isolated browser context per run. Headless mode, locale and channel come from the "Browser" section
/// (<see cref="BrowserSettings"/>), the same variables as the local Worker (Browser__Headless=true is required).
/// </summary>
public class CloudBrowserSettings
{
    public const string SectionName = "CloudBrowser";

    /// <summary>Browser contexts open at the same time in this instance (memory bound). Extra runs wait for a slot.</summary>
    public int MaxConcurrentContexts { get; set; } = 2;

    public string TimezoneId { get; set; } = "America/Sao_Paulo";

    /// <summary>Default timeout of every Playwright action/navigation in a context.</summary>
    public int ActionTimeoutSeconds { get; set; } = 30;

    /// <summary>
    /// A context open longer than this is considered stuck and closed by the watchdog. Must be longer than
    /// BotQueue:RunTimeoutMinutes (the run's own timeout closes the context first).
    /// </summary>
    public int MaxContextMinutes { get; set; } = 40;

    /// <summary>Most Easy Apply applications per run (the local bot's JobSearch:MaxApplicationsPerRun).</summary>
    public int MaxApplicationsPerRun { get; set; } = 10;

    /// <summary>Most form steps per application (the local bot's JobSearch:MaxFormSteps).</summary>
    public int MaxFormSteps { get; set; } = 20;

    /// <summary>Most new external jobs a run takes from the second search (without the Easy Apply filter).</summary>
    public int MaxExternalJobsPerRun { get; set; } = 10;

    /// <summary>Most result pages read by the second search.</summary>
    public int MaxExternalPages { get; set; } = 3;

    /// <summary>
    /// Chromium's own sandbox. Needs a non-root user (and, in a container, Chromium's seccomp profile); with false the
    /// container is the only isolation boundary between the browser and the host.
    /// </summary>
    public bool ChromiumSandbox { get; set; } = true;
}
