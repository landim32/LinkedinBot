using System.Text;
using LinkedinBot.Domain.Saas.Services;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.AppServices;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;

namespace LinkedinBot.Infra.Saas.AppServices;

/// <summary>
/// One cloud bot cycle for one user's search — the local Worker's cycle, per user: an isolated browser
/// context with the user's LinkedIn session, the user's search settings and resume. The local bot's LinkedIn
/// services (search, apply, login) are reused unchanged, created per run with the user's options.
/// Runs inside a job whose current user is the run's user (tenant-filtered vault, resume and history).
/// </summary>
public class CloudBotRunAppService : ICloudBotRunAppService
{
    private const string FeedUrl = "https://www.linkedin.com/feed/";

    private readonly IBrowserPoolAppService _browsers;
    private readonly ILinkedInSessionVault _vault;
    private readonly ILinkedInSessionService _sessions;
    private readonly IResumeAppService _resumes;
    private readonly IJobTrackingService _jobs;
    private readonly ICurrentUserAccessor _currentUser;
    private readonly OpenAISettings _openAi;
    private readonly CloudBrowserSettings _settings;
    private readonly ILoggerFactory _loggers;
    private readonly ILogger<CloudBotRunAppService> _logger;

    public CloudBotRunAppService(
        IBrowserPoolAppService browsers,
        ILinkedInSessionVault vault,
        ILinkedInSessionService sessions,
        IResumeAppService resumes,
        IJobTrackingService jobs,
        ICurrentUserAccessor currentUser,
        IOptions<OpenAISettings> openAi,
        IOptions<CloudBrowserSettings> settings,
        ILoggerFactory loggers)
    {
        _browsers = browsers;
        _vault = vault;
        _sessions = sessions;
        _resumes = resumes;
        _jobs = jobs;
        _currentUser = currentUser;
        _openAi = openAi.Value;
        _settings = settings.Value;
        _loggers = loggers;
        _logger = loggers.CreateLogger<CloudBotRunAppService>();
    }

    public async Task<CloudBotRunResult> RunAsync(SearchPreference search, CancellationToken cancellationToken)
    {
        if (_currentUser.UserId == Guid.Empty || search.UserId != _currentUser.UserId)
            throw new InvalidOperationException("The run's search does not belong to the job's user.");

        var resume = await _resumes.GetAsync();
        if (resume is null || string.IsNullOrWhiteSpace(resume.Markdown))
            return CloudBotRunResult.Skip("No resume: upload one in the panel.");

        var storageState = await _vault.GetStorageStateAsync();
        var credentials = await _vault.GetCredentialsAsync();
        if (storageState is null && credentials is null)
            return CloudBotRunResult.Skip("No LinkedIn session: connect LinkedIn in the panel or the extension.");

        await using var browser = await _browsers.AcquireAsync(_currentUser.UserId, storageState, cancellationToken);
        try
        {
            if (!await EnsureLoggedInAsync(browser.Page, credentials))
                return CloudBotRunResult.Skip("LinkedIn session expired or login refused: reconnect LinkedIn.");

            await RunCycleAsync(browser.Page, search, resume.Markdown, cancellationToken);
            await KeepRefreshedSessionAsync(browser);
            return CloudBotRunResult.Done;
        }
        catch (Exception ex) when (cancellationToken.IsCancellationRequested && ex is not OperationCanceledException)
        {
            // Cancelling closes the context, so the pending Playwright call fails with "target closed".
            throw new OperationCanceledException("The run was cancelled (timeout or shutdown).", ex, cancellationToken);
        }
    }

    private async Task<bool> EnsureLoggedInAsync(IPage page, LinkedInCredentials? credentials)
    {
        await page.GotoAsync(FeedUrl, new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
        if (IsFeed(page.Url))
            return true;

        if (credentials is null)
        {
            _logger.LogWarning("LinkedIn session of user {UserId} is not logged in and there are no stored credentials.", _currentUser.UserId);
            return false;
        }

        // The local bot's login flow, with the user's credentials (never logged).
        var auth = new LinkedInAuthAppService(
            Options.Create(new LinkedInSettings { Email = credentials.Email, Password = credentials.Password }),
            _loggers.CreateLogger<LinkedInAuthAppService>());
        try
        {
            await auth.EnsureLoggedInAsync(page);
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or TimeoutException or PlaywrightException)
        {
            // Usually a security verification nobody can complete in the cloud: retrying would not help.
            _logger.LogWarning("LinkedIn login failed for user {UserId}: {Error}", _currentUser.UserId, ex.Message);
            return false;
        }
    }

    private async Task RunCycleAsync(IPage page, SearchPreference search, string resumeMarkdown, CancellationToken cancellationToken)
    {
        var jobSearch = new JobSearchSettings
        {
            Keywords = search.Keywords,
            GeoId = search.GeoId,
            Distance = search.Distance,
            ExperienceLevel = search.ExperienceLevel,
            RemoteFilter = search.RemoteFilter,
            EasyApply = true,
            SalaryExpectation = search.SalaryExpectation,
            SearchIntervalMinutes = search.SearchIntervalMinutes,
            MaxApplicationsPerRun = _settings.MaxApplicationsPerRun,
            MaxFormSteps = _settings.MaxFormSteps,
            InteractivePrompt = false
        };
        var options = Options.Create(jobSearch);
        var ai = new SaasChatGptAppService(_openAi, resumeMarkdown, search.SalaryExpectation, _loggers.CreateLogger<SaasChatGptAppService>());
        var searchService = new LinkedInSearchAppService(options, _loggers.CreateLogger<LinkedInSearchAppService>());
        var applyService = new LinkedInApplyAppService(ai, options, _loggers.CreateLogger<LinkedInApplyAppService>());

        var allJobs = await searchService.CollectJobsAsync(page);

        // Every collected job is tracked (Found). Jobs left half-way by an earlier run (Found/Analyzed/AutoApply)
        // continue from where they stopped; finished ones (and ManualPending, waiting for the user) are skipped.
        var pending = new List<(JobListing Listing, UserJob Job)>();
        foreach (var listing in allJobs)
        {
            var tracked = await _jobs.TrackFoundAsync(listing, search.Id);
            if (JobStatusFlow.NeedsBot(tracked.JobStatus))
                pending.Add((listing, tracked));
        }
        _logger.LogInformation("Search {SearchId}: {Found} jobs found, {Pending} to process.", search.Id, allJobs.Count, pending.Count);

        var applied = 0;
        foreach (var (listing, job) in pending)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (applied >= _settings.MaxApplicationsPerRun)
                break; // the rest stays in its status for the next run

            try
            {
                if (job.JobStatus == JobStatus.Found)
                    await _jobs.RecordAnalysisAsync(job, await ai.AnalyzeJobCompatibilityAsync(listing));

                if (job.JobStatus == JobStatus.Analyzed)
                {
                    var compatible = job.IsCompatibleByAi == true && job.ConfidenceScore >= search.CompatibilityThreshold;
                    if (!compatible)
                    {
                        await _jobs.TransitionAsync(job, JobStatus.Incompatible,
                            $"Score {job.ConfidenceScore:P0} below {search.CompatibilityThreshold:P0} or not compatible: {job.AiMessage}");
                        await searchService.DismissJobAsync(page, listing.JobUrl);
                        continue;
                    }

                    if (!listing.IsEasyApply)
                    {
                        await _jobs.TransitionAsync(job, JobStatus.ManualPending, "Not an Easy Apply job: apply on the company's site.");
                        continue;
                    }

                    await _jobs.TransitionAsync(job, JobStatus.AutoApply, "Compatible Easy Apply job.");
                }

                // AutoApply
                await page.GotoAsync(listing.JobUrl, new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
                await Task.Delay(Random.Shared.Next(2000, 4000), cancellationToken);

                // No interactive prompt in the cloud: unrecognized forms are skipped (ManualPending: issue #12).
                if (await applyService.ApplyToJobAsync(page, listing, null))
                {
                    await _jobs.TransitionAsync(job, JobStatus.Applied, "Applied with Easy Apply.");
                    applied++;
                }
                else
                {
                    await _jobs.TransitionAsync(job, JobStatus.Failed, "Application process failed.");
                }

                await Task.Delay(Random.Shared.Next(3000, 7000), cancellationToken);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested && ex is not OperationCanceledException)
            {
                // One bad job must not fail the whole run (same as the local Worker).
                _logger.LogError(ex, "Error processing job {Title} at {Company}.", listing.Title, listing.Company);
                if (!JobStatusFlow.IsFinal(job.JobStatus))
                    await _jobs.TransitionAsync(job, JobStatus.Failed, ex.Message);
            }
        }

        _logger.LogInformation("Search {SearchId}: applied to {Applied} job(s).", search.Id, applied);
    }

    /// <summary>LinkedIn refreshes cookies while browsing; keep them so the session lasts longer.</summary>
    private async Task KeepRefreshedSessionAsync(IBrowserSession browser)
    {
        try
        {
            var json = await browser.ExportStorageStateAsync();
            await using var content = new MemoryStream(Encoding.UTF8.GetBytes(json));
            await _sessions.SaveStorageStateAsync(content, content.Length);
        }
        catch (Exception ex) when (ex is AppException or PlaywrightException)
        {
            _logger.LogWarning("Could not keep the refreshed LinkedIn session of user {UserId}: {Error}", _currentUser.UserId, ex.Message);
        }
    }

    private static bool IsFeed(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && (uri.Host == "linkedin.com" || uri.Host.EndsWith(".linkedin.com", StringComparison.OrdinalIgnoreCase))
        && uri.AbsolutePath.StartsWith("/feed", StringComparison.OrdinalIgnoreCase);
}
