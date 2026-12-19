using System.Text.Json;
using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.Models;
using Microsoft.Extensions.Logging;

namespace LinkedinBot.Domain.Saas.Services;

/// <summary>
/// The status flow of the current user's jobs (constitution, Principle IV: the decisions live in Domain; the cloud
/// cycle in Infra only reports what happened in the browser).
/// </summary>
public class JobTrackingService : IJobTrackingService
{
    private readonly IUserJobRepository _jobs;
    private readonly ILogger<JobTrackingService> _logger;

    public JobTrackingService(IUserJobRepository jobs, ILogger<JobTrackingService> logger)
    {
        _jobs = jobs;
        _logger = logger;
    }

    public async Task<UserJob> TrackFoundAsync(JobListing listing, long searchPreferenceId)
    {
        ArgumentNullException.ThrowIfNull(listing);

        var jobUrl = Truncate(listing.JobUrl, UserJob.JOB_URL_MAX_LENGTH)!;
        if (await _jobs.GetByUrlAsync(jobUrl) is { } existing)
            return existing;

        var now = DateTime.UtcNow;
        var job = new UserJob
        {
            SearchPreferenceId = searchPreferenceId,
            JobUrl = jobUrl,
            Title = Truncate(listing.Title, UserJob.TITLE_MAX_LENGTH)!,
            Company = Truncate(listing.Company, UserJob.COMPANY_MAX_LENGTH)!,
            Location = Truncate(listing.Location, UserJob.LOCATION_MAX_LENGTH)!,
            Description = Truncate(listing.Description, UserJob.DESCRIPTION_MAX_LENGTH),
            Status = JobStatus.Found,
            Reason = UserJob.REASON_FOUND,
            FoundAt = now,
            UpdatedAt = now
        };
        await _jobs.InsertAsync(job, new JobStatusTransition { ToStatus = JobStatus.Found, Reason = job.Reason, CreatedAt = now });
        return job;
    }

    public Task RecordAnalysisAsync(UserJob job, bool shouldApply, CompatibilityResult compatibility)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(compatibility);
        EnsureCanTransition(job, JobStatus.Analyzed);

        var now = DateTime.UtcNow;
        return ChangeStatusAsync(job, JobStatus.Analyzed, compatibility.Reasoning, now, j =>
        {
            j.ShouldApply = shouldApply;
            j.ConfidenceScore = compatibility.ConfidenceScore;
            j.AiMessage = Truncate(compatibility.Reasoning, UserJob.AI_MESSAGE_MAX_LENGTH);
            j.KeyMatchingSkills = ToJson(compatibility.KeyMatchingSkills);
            j.MissingRequirements = ToJson(compatibility.MissingRequirements);
            j.AnalyzedAt = now;
        });
    }

    public Task RecordDecisionAsync(UserJob job, CloudJobDecision decision)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(decision);
        if (job.Status != JobStatus.Analyzed)
            throw new InvalidOperationException($"Job {job.UserJobId}: only an analyzed job is routed (status {job.Status}).");

        return ChangeStatusAsync(job, decision.Status, decision.Reason, DateTime.UtcNow);
    }

    public Task RecordApplicationAsync(UserJob job, bool applied)
    {
        ArgumentNullException.ThrowIfNull(job);
        if (job.Status != JobStatus.AutoApply)
            throw new InvalidOperationException($"Job {job.UserJobId}: only an AutoApply job is applied to (status {job.Status}).");

        var now = DateTime.UtcNow;
        return applied
            ? ChangeStatusAsync(job, JobStatus.Applied, UserJob.REASON_APPLIED, now, j => j.AppliedAt = now)
            : ChangeStatusAsync(job, JobStatus.ManualPending, UserJob.REASON_APPLY_FAILED, now);
    }

    public async Task RecordErrorAsync(UserJob job)
    {
        ArgumentNullException.ThrowIfNull(job);
        if (!JobStatusFlow.NeedsBot(job.Status))
            return; // already decided (e.g. the error came after the status was saved)

        var now = DateTime.UtcNow;
        var attempts = job.ProcessingAttempts + 1;
        if (attempts >= UserJob.MAX_PROCESSING_ATTEMPTS)
        {
            await ChangeStatusAsync(job, JobStatus.Failed, UserJob.REASON_ERROR, now, j => j.ProcessingAttempts = attempts);
            return;
        }

        job.ProcessingAttempts = attempts;
        job.UpdatedAt = now;
        await _jobs.UpdateAsync(job);
        _logger.LogInformation("Job {UserJobId} failed (attempt {Attempt} of {Max}): it stays {Status} for the next run.",
            job.UserJobId, attempts, UserJob.MAX_PROCESSING_ATTEMPTS, job.Status);
    }

    private async Task ChangeStatusAsync(UserJob job, JobStatus to, string? reason, DateTime now, Action<UserJob>? apply = null)
    {
        EnsureCanTransition(job, to);

        var from = job.Status;
        reason = Truncate(reason, UserJob.REASON_MAX_LENGTH);
        apply?.Invoke(job);
        job.Status = to;
        job.Reason = reason;
        job.UpdatedAt = now;

        // The repository restores the job if saving fails, so a failed save never leaves a half-changed job behind.
        await _jobs.UpdateAsync(job, new JobStatusTransition
        {
            UserJobId = job.UserJobId,
            FromStatus = from,
            ToStatus = to,
            Reason = reason,
            Score = job.ConfidenceScore,
            CreatedAt = now
        });
        _logger.LogDebug("Job {UserJobId}: {From} → {To}.", job.UserJobId, from, to);
    }

    private static void EnsureCanTransition(UserJob job, JobStatus to)
    {
        if (!JobStatusFlow.CanTransition(job.Status, to))
            throw new InvalidOperationException($"Job {job.UserJobId}: invalid status change {job.Status} → {to}.");
    }

    private static string? ToJson(List<string>? values) =>
        values is { Count: > 0 } ? Truncate(JsonSerializer.Serialize(values), UserJob.SKILLS_MAX_LENGTH) : null;

    private static string? Truncate(string? value, int maxLength) =>
        value is null || value.Length <= maxLength ? value : value[..maxLength];
}
