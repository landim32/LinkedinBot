using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.DTO.LinkedInSessions;
using LinkedinBot.DTO.Models;

namespace LinkedinBot.Infra.Saas.AppServices;

/// <summary>
/// Scoped, CloudWorker only: the settings of the run being executed in this DI scope (the user's search, resume and
/// LinkedIn credentials). <c>SaasInitializer.RegisterCloudBot()</c> exposes them as the local bot's
/// <c>IOptions&lt;JobSearchSettings&gt;</c>, <c>IOptions&lt;LinkedInSettings&gt;</c> and <c>IOptions&lt;ResumeSettings&gt;</c>, so the
/// local LinkedIn services are resolved through DI, unchanged, with the user's values. Configured by
/// <see cref="CloudBotRunAppService"/> in the run's own scope before anything that reads it is resolved.
/// </summary>
public class CloudRunContext
{
    private JobSearchSettings? _jobSearch;
    private LinkedInSettings? _linkedIn;
    private ResumeSettings? _resume;
    private string? _resumeMarkdown;
    private TimeProvider _clock = TimeProvider.System;
    private DateTimeOffset _externalSearchDeadline = DateTimeOffset.MaxValue;

    public bool IsConfigured => _jobSearch is not null;

    /// <summary>Set by the cycle once LinkedIn was reached logged in, even if the access is lost later.</summary>
    public bool AccessConfirmed { get; set; }

    public JobSearchSettings JobSearch => _jobSearch ?? throw NotConfigured();
    public LinkedInSettings LinkedIn => _linkedIn ?? throw NotConfigured();
    public ResumeSettings Resume => _resume ?? throw NotConfigured();
    public string ResumeMarkdown => _resumeMarkdown ?? throw NotConfigured();

    /// <summary>True when the user stored e-mail/password (the login flow can run).</summary>
    public bool HasCredentials => !string.IsNullOrEmpty(LinkedIn.Email) && !string.IsNullOrEmpty(LinkedIn.Password);

    /// <summary>Most new external jobs of the second search.</summary>
    public int MaxExternalJobs { get; private set; }

    /// <summary>Most result pages of the second search.</summary>
    public int MaxExternalPages { get; private set; }

    /// <summary>False once the run is too close to its timeout to start more external jobs.</summary>
    public bool HasTimeForExternalJobs => _clock.GetUtcNow() < _externalSearchDeadline;

    /// <summary>
    /// Starts collecting external jobs with half of the time left, so the other half can process them. The result tells
    /// whether the collection's time is over.
    /// </summary>
    public Func<bool> StartExternalCollection()
    {
        var now = _clock.GetUtcNow();
        var end = now + (_externalSearchDeadline - now) / 2;
        return () => _clock.GetUtcNow() >= end;
    }

    /// <param name="resumePdfPath">The user's PDF written for this run (Easy Apply upload), or null for no upload.</param>
    public void Configure(SearchPreference search, string resumeMarkdown, LinkedInCredentials? credentials,
        string? resumePdfPath, CloudBrowserSettings settings, DateTimeOffset? externalSearchDeadline = null,
        TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(search);
        ArgumentNullException.ThrowIfNull(settings);
        if (IsConfigured)
            throw new InvalidOperationException("The cloud run context is already configured for this scope.");

        _jobSearch = new JobSearchSettings
        {
            Keywords = search.Keywords,
            GeoId = search.GeoId,
            Distance = search.Distance,
            ExperienceLevel = search.ExperienceLevel,
            RemoteFilter = search.RemoteFilter,
            EasyApply = true,
            SalaryExpectation = search.SalaryExpectation,
            SearchIntervalMinutes = search.SearchIntervalMinutes,
            MaxApplicationsPerRun = settings.MaxApplicationsPerRun,
            MaxFormSteps = settings.MaxFormSteps,
            // No human in the cloud: unrecognized forms are skipped with a Warning (Principle IV).
            InteractivePrompt = false
        };
        _linkedIn = new LinkedInSettings
        {
            Email = credentials?.Email ?? string.Empty,
            Password = credentials?.Password ?? string.Empty
        };
        _resume = new ResumeSettings { MarkdownPath = string.Empty, PdfPath = resumePdfPath ?? string.Empty };
        _resumeMarkdown = resumeMarkdown;
        MaxExternalJobs = settings.MaxExternalJobsPerRun;
        MaxExternalPages = settings.MaxExternalPages;
        _externalSearchDeadline = externalSearchDeadline ?? DateTimeOffset.MaxValue;
        _clock = clock ?? TimeProvider.System;
    }

    private static InvalidOperationException NotConfigured() =>
        new("The cloud run context was not configured: resolve the LinkedIn services only inside a cloud run scope.");

    public override string ToString() => $"CloudRunContext {{ Configured = {IsConfigured} }}";
}
