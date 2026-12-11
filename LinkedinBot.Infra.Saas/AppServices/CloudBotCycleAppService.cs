using System.Text.Json;
using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.Domain.Services.Interfaces;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging;
using Microsoft.Playwright;

namespace LinkedinBot.Infra.Saas.AppServices;

/// <summary>
/// The local Worker's cycle for one user's search, in the cloud (Scoped, resolved in the run's own DI scope after
/// <see cref="CloudRunContext"/> is configured): login check, search, AI analysis, routing and Easy Apply. Every
/// collaborator comes from DI: the local LinkedIn services (unchanged, reading the user's settings through the scoped
/// options), the local <see cref="IJobAnalyzerService"/> with the search's threshold, the cloud routing decision
/// (Domain.Saas) and the user's job history. No application decision is taken here (Principle IV).
/// </summary>
public class CloudBotCycleAppService
{
    internal const string FEED_URL = "https://www.linkedin.com/feed/";

    private readonly ILinkedInAuthAppService _auth;
    private readonly ILinkedInSearchAppService _search;
    private readonly ILinkedInApplyAppService _apply;
    private readonly IJobAnalyzerService _analyzer;
    private readonly ICloudJobRoutingService _routing;
    private readonly IJobHistoryAppService _history;
    private readonly CloudRunContext _run;
    private readonly ILogger<CloudBotCycleAppService> _logger;

    /// <summary>Pause between jobs (anti-automation pacing); tests set it to zero.</summary>
    internal Func<int, int, TimeSpan> Pause { get; set; } = (min, max) => TimeSpan.FromMilliseconds(Random.Shared.Next(min, max));

    public CloudBotCycleAppService(
        ILinkedInAuthAppService auth,
        ILinkedInSearchAppService search,
        ILinkedInApplyAppService apply,
        IJobAnalyzerService analyzer,
        ICloudJobRoutingService routing,
        IJobHistoryAppService history,
        CloudRunContext run,
        ILogger<CloudBotCycleAppService> logger)
    {
        _auth = auth;
        _search = search;
        _apply = apply;
        _analyzer = analyzer;
        _routing = routing;
        _history = history;
        _run = run;
        _logger = logger;
    }

    /// <summary>
    /// Runs the cycle. <paramref name="cancellationToken"/> is cancelled by the run timeout, the shutdown or the browser
    /// context closing: the cycle then stops and the jobs not processed yet are left for the next run (never recorded
    /// as failed).
    /// </summary>
    public async Task<CloudBotRunResult> RunAsync(IPage page, SearchPreference search, CancellationToken cancellationToken)
    {
        if (!await IsLoggedInAsync(page, cancellationToken))
            return CloudBotRunResult.Skip(BotRun.REASON_LINKEDIN_LOGIN_FAILED);

        var allJobs = await _search.CollectJobsAsync(page);
        cancellationToken.ThrowIfCancellationRequested();

        // Jobs already analyzed by any earlier run of this user are skipped, like in the local Worker.
        var newJobs = allJobs.Where(j => !_history.IsJobAnalyzed(j.JobUrl)).ToList();
        _logger.LogInformation("Search {SearchId}: {Found} job(s) found, {New} new.", search.SearchPreferenceId, allJobs.Count, newJobs.Count);

        var maxApplications = _run.JobSearch.MaxApplicationsPerRun;
        var applied = 0;
        foreach (var job in newJobs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (applied >= maxApplications)
                break; // the rest is picked up by the next run

            try
            {
                if (await ProcessJobAsync(page, job, search, cancellationToken))
                    applied++;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested && ex is not OperationCanceledException)
            {
                // One bad job must not fail the whole run (same as the local Worker). The detail stays in the log.
                _logger.LogError(ex, "Error processing job {Title} at {Company}.", job.Title, job.Company);
                await SaveAsync(job, ApplicationStatus.Failed, UserJob.REASON_ERROR, null);
            }
        }

        _logger.LogInformation("Search {SearchId}: applied to {Applied} job(s).", search.SearchPreferenceId, applied);
        return CloudBotRunResult.Done;
    }

    private async Task<bool> ProcessJobAsync(IPage page, JobListing job, SearchPreference search, CancellationToken cancellationToken)
    {
        var (shouldApply, compatibility) = await _analyzer.EvaluateJobAsync(job, search.CompatibilityThreshold);
        cancellationToken.ThrowIfCancellationRequested();
        var decision = _routing.Decide(job, shouldApply, compatibility);

        switch (decision.Action)
        {
            case CloudJobAction.Dismiss:
                await SaveAsync(job, decision.Status!.Value, decision.Reason, compatibility);
                await _search.DismissJobAsync(page, job.JobUrl);
                return false;

            case CloudJobAction.Skip:
                await SaveAsync(job, decision.Status!.Value, decision.Reason, compatibility);
                return false;
        }

        await page.GotoAsync(job.JobUrl, new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
        await Task.Delay(Pause(2000, 4000), cancellationToken);

        // No interactive prompt in the cloud: unrecognized forms are skipped (InteractivePrompt=false).
        var success = await _apply.ApplyToJobAsync(page, job, null);
        // A context closed in the middle of the form: leave the job for the next run.
        cancellationToken.ThrowIfCancellationRequested();

        await SaveAsync(job,
            success ? ApplicationStatus.Applied : ApplicationStatus.Failed,
            success ? null : UserJob.REASON_APPLY_FAILED,
            compatibility,
            success ? DateTime.UtcNow : null);

        await Task.Delay(Pause(3000, 7000), cancellationToken);
        return success;
    }

    private async Task<bool> IsLoggedInAsync(IPage page, CancellationToken cancellationToken)
    {
        if (_run.HasCredentials)
        {
            try
            {
                // The local bot's login flow, with the user's credentials (never logged).
                await _auth.EnsureLoggedInAsync(page);
                return true;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested
                && ex is InvalidOperationException or TimeoutException or PlaywrightException)
            {
                // Usually a security verification nobody can complete in the cloud: retrying would not help.
                _logger.LogWarning("LinkedIn login failed for the run's user ({ExceptionType}).", ex.GetType().Name);
                return false;
            }
        }

        // Storage state only: no password to log in with, so just check that the session reaches the feed.
        await page.GotoAsync(FEED_URL, new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
        if (IsFeed(page.Url))
            return true;

        _logger.LogWarning("The stored LinkedIn session is no longer logged in and there are no stored credentials.");
        return false;
    }

    private Task SaveAsync(JobListing job, ApplicationStatus status, string? reason, CompatibilityResult? compatibility, DateTime? appliedAt = null) =>
        _history.SaveJobResultAsync(new JobHistoryEntry
        {
            JobUrl = job.JobUrl,
            Title = job.Title,
            Company = job.Company,
            Location = job.Location,
            Description = job.Description,
            Status = status.ToString(),
            Reason = reason,
            ConfidenceScore = compatibility?.ConfidenceScore,
            AiMessage = compatibility?.Reasoning,
            KeyMatchingSkills = compatibility?.KeyMatchingSkills is { Count: > 0 } ? JsonSerializer.Serialize(compatibility.KeyMatchingSkills) : null,
            MissingRequirements = compatibility?.MissingRequirements is { Count: > 0 } ? JsonSerializer.Serialize(compatibility.MissingRequirements) : null,
            AnalyzedAt = DateTime.UtcNow,
            AppliedAt = appliedAt
        });

    internal static bool IsFeed(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && (uri.Host.Equals("linkedin.com", StringComparison.OrdinalIgnoreCase)
            || uri.Host.EndsWith(".linkedin.com", StringComparison.OrdinalIgnoreCase))
        && uri.AbsolutePath.StartsWith("/feed", StringComparison.OrdinalIgnoreCase);
}
