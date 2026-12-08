using System.Text.Json;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging;

namespace LinkedinBot.Domain.Saas.Services;

public class JobTrackingService : IJobTrackingService
{
    public const int MAX_REASON_LENGTH = 1000;

    private readonly IUserJobAppService _jobs;
    private readonly ILogger<JobTrackingService> _logger;

    public JobTrackingService(IUserJobAppService jobs, ILogger<JobTrackingService> logger)
    {
        _jobs = jobs;
        _logger = logger;
    }

    public async Task<UserJob> TrackFoundAsync(JobListing listing, Guid searchPreferenceId)
    {
        if (await _jobs.GetByUrlAsync(listing.JobUrl) is { } existing)
            return existing;

        var now = DateTime.UtcNow;
        var job = new UserJob
        {
            JobUrl = listing.JobUrl,
            Title = listing.Title,
            Company = listing.Company,
            Location = listing.Location,
            Description = listing.Description,
            JobStatus = JobStatus.Found,
            SearchPreferenceId = searchPreferenceId,
            FoundAt = now,
            AnalyzedAt = now,
            UpdatedAt = now
        };
        await _jobs.AddAsync(job, new JobStatusTransition { ToStatus = JobStatus.Found, At = now });
        return job;
    }

    public Task RecordAnalysisAsync(UserJob job, CompatibilityResult result)
    {
        job.IsCompatibleByAi = result.IsCompatible;
        job.ConfidenceScore = result.ConfidenceScore;
        job.AiMessage = result.Reasoning;
        job.KeyMatchingSkills = result.KeyMatchingSkills.Count > 0 ? JsonSerializer.Serialize(result.KeyMatchingSkills) : null;
        job.MissingRequirements = result.MissingRequirements.Count > 0 ? JsonSerializer.Serialize(result.MissingRequirements) : null;
        job.AnalyzedAt = DateTime.UtcNow;
        return TransitionAsync(job, JobStatus.Analyzed, result.Reasoning);
    }

    public async Task TransitionAsync(UserJob job, JobStatus to, string? reason = null)
    {
        var from = job.JobStatus;
        if (!JobStatusFlow.CanTransition(from, to))
            throw new InvalidOperationException($"Job {job.Id}: invalid status change {from} → {to}.");

        var now = DateTime.UtcNow;
        reason = Truncate(reason);
        job.JobStatus = to;
        job.Reason = reason;
        job.UpdatedAt = now;
        if (to == JobStatus.Applied)
            job.AppliedAt = now;

        await _jobs.UpdateAsync(job, new JobStatusTransition
        {
            FromStatus = from,
            ToStatus = to,
            Reason = reason,
            Score = job.ConfidenceScore,
            At = now
        });
        _logger.LogDebug("Job {JobId}: {From} → {To}.", job.Id, from, to);
    }

    private static string? Truncate(string? value) =>
        value is null || value.Length <= MAX_REASON_LENGTH ? value : value[..MAX_REASON_LENGTH];
}
