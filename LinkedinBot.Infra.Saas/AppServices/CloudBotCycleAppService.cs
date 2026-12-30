using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.Domain.Services.Interfaces;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.AppServices;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging;
using Microsoft.Playwright;

namespace LinkedinBot.Infra.Saas.AppServices;

/// <summary>
/// The local Worker's cycle for one user's search, in the cloud (Scoped, resolved in the run's own DI scope after
/// <see cref="CloudRunContext"/> is configured): login check, search, AI analysis, routing and Easy Apply. Every
/// collaborator comes from DI: the local LinkedIn services (unchanged, reading the user's settings through the scoped
/// options), the local <see cref="IJobAnalyzerService"/> with the search's threshold, the cloud routing decision and the
/// job status flow (Domain.Saas). No application decision is taken here (Principle IV): this class only drives the
/// browser and reports what happened to <see cref="IJobTrackingService"/>.
/// </summary>
public class CloudBotCycleAppService
{
    internal const string FEED_URL = "https://www.linkedin.com/feed/";

    private readonly ILinkedInAuthAppService _auth;
    private readonly ILinkedInSearchAppService _search;
    private readonly ILinkedInApplyAppService _apply;
    private readonly IJobAnalyzerService _analyzer;
    private readonly IExternalApplyUrlAppService _applyUrls;
    private readonly ICloudJobRoutingService _routing;
    private readonly IJobTrackingService _tracking;
    private readonly CloudRunContext _run;
    private readonly ILogger<CloudBotCycleAppService> _logger;

    /// <summary>Set once the access is confirmed.</summary>
    private AccessWatch? _watch;

    /// <summary>Pause between jobs (anti-automation pacing); tests set it to zero.</summary>
    internal Func<int, int, TimeSpan> Pause { get; set; } = (min, max) => TimeSpan.FromMilliseconds(Random.Shared.Next(min, max));

    internal const int APPLICATION_RECORD_ATTEMPTS = 3;

    /// <summary>Wait before recording a sent application again (1 s, 2 s); tests set it to zero.</summary>
    internal Func<int, TimeSpan> RetryDelay { get; set; } = attempt => TimeSpan.FromSeconds(attempt);

    public CloudBotCycleAppService(
        ILinkedInAuthAppService auth,
        ILinkedInSearchAppService search,
        ILinkedInApplyAppService apply,
        IExternalApplyUrlAppService applyUrls,
        IJobAnalyzerService analyzer,
        ICloudJobRoutingService routing,
        IJobTrackingService tracking,
        CloudRunContext run,
        ILogger<CloudBotCycleAppService> logger)
    {
        _auth = auth;
        _search = search;
        _apply = apply;
        _applyUrls = applyUrls;
        _analyzer = analyzer;
        _routing = routing;
        _tracking = tracking;
        _run = run;
        _logger = logger;
    }

    /// <summary>
    /// Runs the cycle. <paramref name="cancellationToken"/> is cancelled by the run timeout, the shutdown or the browser
    /// context closing: the cycle then stops and the jobs not processed yet keep their status for the next run (never
    /// recorded as failed).
    /// </summary>
    public async Task<CloudBotRunResult> RunAsync(IPage page, SearchPreference search, CancellationToken cancellationToken)
    {
        var access = await _auth.TryLogInAsync(page, cancellationToken);
        // A context closed during the login is a cancellation, not a lost access.
        cancellationToken.ThrowIfCancellationRequested();
        if (access != LinkedInAccess.Confirmed)
            return CloudBotRunResult.Lost(access);
        _run.AccessConfirmed = true;

        using var watch = new AccessWatch(page);
        _watch = watch;
        try
        {
            return await RunLoggedInAsync(page, search, cancellationToken);
        }
        catch (LinkedInAccessLostException ex)
        {
            return CloudBotRunResult.Lost(ex.Access);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Closing the page of a logged-out run fails whatever was waiting on it.
            if (await watch.CheckAsync() is { } lost)
                return CloudBotRunResult.Lost(lost);
            throw;
        }
    }

    /// <summary>Stops the cycle when LinkedIn logged it out.</summary>
    private async Task ThrowIfAccessLostAsync(CancellationToken cancellationToken)
    {
        var lost = await _watch!.CheckAsync();
        cancellationToken.ThrowIfCancellationRequested();
        if (lost is { } access)
            throw new LinkedInAccessLostException(access);
    }

    private async Task<CloudBotRunResult> RunLoggedInAsync(IPage page, SearchPreference search, CancellationToken cancellationToken)
    {
        var allJobs = await _search.CollectJobsAsync(page);
        await ThrowIfAccessLostAsync(cancellationToken);

        // Every collected job is tracked (Found). Jobs left half-way by an earlier run (Found, Analyzed, AutoApply)
        // continue where they stopped; the others are finished or wait for the user (ManualPending).
        var pending = new List<(JobListing Listing, UserJob Job)>();
        foreach (var listing in allJobs)
        {
            var job = await _tracking.TrackFoundAsync(listing, search.SearchPreferenceId);
            if (JobStatusFlow.NeedsBot(job.Status))
                pending.Add((listing, job));
        }
        _logger.LogInformation("Search {SearchId}: {Found} job(s) found, {Pending} to process.",
            search.SearchPreferenceId, allJobs.Count, pending.Count);

        var maxApplications = _run.JobSearch.MaxApplicationsPerRun;
        var applied = 0;
        foreach (var (listing, job) in pending)
        {
            await ThrowIfAccessLostAsync(cancellationToken);
            if (applied >= maxApplications)
                break; // the rest keeps its status for the next run

            if (await TryProcessJobAsync(page, listing, job, search, cancellationToken))
                applied++;
        }

        await RunExternalSearchAsync(page, search, allJobs.Select(j => j.JobUrl).ToHashSet(), cancellationToken);

        _logger.LogInformation("Search {SearchId}: applied to {Applied} job(s).", search.SearchPreferenceId, applied);
        // A completed run saves its cookies again: never the ones of an access lost at the end.
        await ThrowIfAccessLostAsync(cancellationToken);
        return CloudBotRunResult.Done;
    }

    /// <summary>Processes one job, keeping its errors from ending the run. True when an application was sent.</summary>
    private async Task<bool> TryProcessJobAsync(IPage page, JobListing listing, UserJob job, SearchPreference search, CancellationToken cancellationToken)
    {
        try
        {
            return await ProcessJobAsync(page, listing, job, search, cancellationToken);
        }
        catch (InvalidJobTransitionException ex) when (!cancellationToken.IsCancellationRequested)
        {
            // A bug, not a failure of the job: it keeps its status and attempts (#48).
            _logger.LogError(ex, "Invalid status change of job {UserJobId}: {From} → {To}.", ex.UserJobId, ex.From, ex.To);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested
            && ex is not OperationCanceledException and not LinkedInAccessLostException)
        {
            // A logged-out run is not an error of the job: no attempt is counted.
            await ThrowIfAccessLostAsync(cancellationToken);
            // One bad job must not fail the whole run (same as the local Worker). The detail stays in the log;
            // the job is retried by a later run and only fails after UserJob.MAX_PROCESSING_ATTEMPTS.
            _logger.LogError(LogSafe.Of(ex), "Error processing job {UserJobId}.", job.UserJobId);
            await RecordErrorAsync(job);
        }

        return false;
    }

    /// <summary>
    /// The search without the Easy Apply filter, so external jobs show up for the user. It runs after the applications,
    /// respects the run's time and never changes the run's result (only cancellation is thrown).
    /// </summary>
    private async Task RunExternalSearchAsync(IPage page, SearchPreference search, HashSet<string> seen, CancellationToken cancellationToken)
    {
        if (!_run.HasTimeForExternalJobs)
            return;

        try
        {
            async Task<bool> ShouldSkipAsync(string jobUrl) =>
                seen.Contains(jobUrl) // one attempt per job and run
                || (await _tracking.FindAsync(jobUrl) is { } known && !JobStatusFlow.NeedsBot(known.Status));

            // Collected before processing: processing leaves the results page. Tracked right away, so a job is not lost
            // when the time ends before its turn: the next run continues it.
            var collectionIsOver = _run.StartExternalCollection();
            var collected = new List<(JobListing Listing, UserJob Job)>();
            var newJobs = 0;
            await foreach (var listing in _search.CollectAllKindsAsync(page, _run.MaxExternalPages, ShouldSkipAsync,
                collectionIsOver, cancellationToken))
            {
                var tracked = await _tracking.FindAsync(listing.JobUrl);
                if (_routing.BelongsToExternalPass(listing, tracked))
                {
                    collected.Add((listing, await _tracking.TrackFoundAsync(listing, search.SearchPreferenceId)));
                    if (tracked is null)
                        newJobs++;
                }

                if (newJobs >= _run.MaxExternalJobs)
                    break;
            }
            await ThrowIfAccessLostAsync(cancellationToken);

            _logger.LogInformation("Search {SearchId}: {Count} external job(s) to process, {New} new.",
                search.SearchPreferenceId, collected.Count, newJobs);

            foreach (var (listing, job) in collected)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!_run.HasTimeForExternalJobs)
                    break;
                await ThrowIfAccessLostAsync(cancellationToken);

                if (JobStatusFlow.NeedsBot(job.Status))
                    await TryProcessJobAsync(page, listing, job, search, cancellationToken);
            }
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested
            && ex is not OperationCanceledException and not LinkedInAccessLostException)
        {
            // The only failure of this search that ends the run: being logged out.
            await ThrowIfAccessLostAsync(cancellationToken);
            // The applications of this run are done: it still ends as completed.
            _logger.LogWarning("The search for external jobs failed ({ExceptionType}).", ex.GetType().Name);
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    private async Task<bool> ProcessJobAsync(IPage page, JobListing listing, UserJob job, SearchPreference search, CancellationToken cancellationToken)
    {
        if (job.Status == JobStatus.Found)
        {
            var (shouldApply, compatibility) = await _analyzer.EvaluateJobAsync(listing, search.CompatibilityThreshold);
            cancellationToken.ThrowIfCancellationRequested();
            await _tracking.RecordAnalysisAsync(job, shouldApply, compatibility);
        }

        // A job left in AutoApply is decided again with what this run saw: it may be external by now.
        if (job.Status is JobStatus.Analyzed or JobStatus.AutoApply)
        {
            var decision = _routing.Decide(listing, job);
            if (decision.Action == CloudJobAction.Retry)
            {
                // A logged-out page shows no apply button.
                await ThrowIfAccessLostAsync(cancellationToken);
                await _tracking.RecordUnknownApplyKindAsync(job);
                return false;
            }

            if (decision.Action == CloudJobAction.Skip)
            {
                var url = await _applyUrls.GetApplyUrlAsync(page, listing, cancellationToken);
                // Cancelled or logged out: the job keeps its status and the next run reads the address again.
                await ThrowIfAccessLostAsync(cancellationToken);
                decision = decision with { ExternalApplyUrl = url };
            }

            if (job.Status != JobStatus.AutoApply || decision.Action != CloudJobAction.Apply)
                await _tracking.RecordDecisionAsync(job, decision);
            if (decision.Action == CloudJobAction.Dismiss)
                await _search.DismissJobAsync(page, listing.JobUrl);
        }

        if (job.Status != JobStatus.AutoApply)
            return false;

        await page.GotoAsync(listing.JobUrl, new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
        await Task.Delay(Pause(2000, 4000), cancellationToken);
        await ThrowIfAccessLostAsync(cancellationToken);

        // Nobody is watching in the cloud: the result tells what happened and the job waits for the user if needed.
        var result = await _apply.TryApplyAsync(page, listing);
        if (result.Outcome != EasyApplyOutcome.Applied)
            _logger.LogInformation("Job {UserJobId}: the application ended as {Outcome} at step {Step}.",
                job.UserJobId, result.Outcome, result.Step);

        if (result.Outcome is EasyApplyOutcome.Applied or EasyApplyOutcome.SubmissionUnconfirmed)
        {
            // A sent (or maybe sent) application cannot be taken back: save it before honoring a cancellation, or the
            // next run would apply again (#47).
            await RecordApplicationWithRetryAsync(job, result);
            await ThrowIfAccessLostAsync(cancellationToken);
        }
        else
        {
            // A context closed in the middle of the form: leave the job in AutoApply for the next run.
            // The same when LinkedIn logged the run out in the middle of the form.
            await ThrowIfAccessLostAsync(cancellationToken);
            await _tracking.RecordApplicationAsync(job, result);
        }

        await Task.Delay(Pause(3000, 7000), cancellationToken);
        return result.Outcome == EasyApplyOutcome.Applied;
    }

    /// <summary>
    /// Saves a sent application, retrying a short database failure. After the last attempt it only logs: the job stays
    /// AutoApply without counting an attempt, and the search skips it because LinkedIn shows it as already applied.
    /// </summary>
    private async Task RecordApplicationWithRetryAsync(UserJob job, EasyApplyResult result)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await _tracking.RecordApplicationAsync(job, result);
                return;
            }
            catch (Exception ex) when (ex is not InvalidJobTransitionException)
            {
                if (attempt >= APPLICATION_RECORD_ATTEMPTS)
                {
                    _logger.LogError(ex, "Could not record the application of job {UserJobId} after {Attempts} attempts.",
                        job.UserJobId, attempt);
                    return;
                }

                // Not the run's token: a cancelled run must still save the application.
                await Task.Delay(RetryDelay(attempt), CancellationToken.None);
            }
        }
    }

    /// <summary>Never throws: a failure here (e.g. the database) must not end the run; the job is retried later.</summary>
    private async Task RecordErrorAsync(UserJob job)
    {
        try
        {
            await _tracking.RecordErrorAsync(job);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not record the error of job {UserJobId}.", job.UserJobId);
        }
    }
}
