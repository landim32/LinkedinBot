using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using LinkedinBot.Infra.Saas.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LinkedinBot.Infra.Saas.Repositories;

/// <summary>
/// The local bot's job history contract over the SaaS jobs of the current user: reads are filtered by the
/// DbContext global query filter and writes always set the owner (never saved without a user). The local
/// <see cref="ApplicationStatus"/> names map to the SaaS <see cref="JobStatus"/> (Skipped = ManualPending), and every
/// saved entry gets its first status transition.
/// </summary>
public class SaasJobHistoryRepository : IJobHistoryAppService
{
    private readonly SaasDbContext _context;
    private readonly IUserJobRepository _jobs;
    private readonly ILogger<SaasJobHistoryRepository> _logger;

    public SaasJobHistoryRepository(SaasDbContext context, IUserJobRepository jobs, ILogger<SaasJobHistoryRepository> logger)
    {
        _context = context;
        _jobs = jobs;
        _logger = logger;
    }

    /// <summary>Nothing to load: the SaaS migrations are applied by SaasInitializer.MigrateSaasDatabaseAsync.</summary>
    public Task LoadAsync() => Task.CompletedTask;

    // Synchronous because the local bot's IJobHistoryAppService contract is synchronous (kept unchanged);
    // it is a single indexed lookup (user_id, job_url).
    public bool IsJobAnalyzed(string jobUrl) =>
        _context.UserJobs.AsNoTracking().Any(e => e.JobUrl == jobUrl);

    public async Task SaveJobResultAsync(JobHistoryEntry entry)
    {
        var job = ToUserJob(entry, _context.CurrentUserId);
        await _jobs.InsertAsync(job, new JobStatusTransition
        {
            ToStatus = job.Status,
            Reason = job.Reason,
            Score = job.ConfidenceScore,
            CreatedAt = job.UpdatedAt
        });
        entry.Id = checked((int)job.UserJobId);
        _logger.LogDebug("Saved job history entry {UserJobId}.", job.UserJobId);
    }

    public async Task<List<JobHistoryEntry>> GetHistoryAsync()
    {
        var jobs = await _context.UserJobs.AsNoTracking().OrderByDescending(e => e.UpdatedAt).ToListAsync();
        return jobs.Select(ToEntry).ToList();
    }

    internal static UserJob ToUserJob(JobHistoryEntry entry, long userId)
    {
        var status = ParseStatus(entry.Status);
        return new UserJob
        {
            UserId = userId,
            JobUrl = Truncate(entry.JobUrl, UserJob.JOB_URL_MAX_LENGTH)!,
            Title = Truncate(entry.Title, UserJob.TITLE_MAX_LENGTH)!,
            Company = Truncate(entry.Company, UserJob.COMPANY_MAX_LENGTH)!,
            Location = Truncate(entry.Location, UserJob.LOCATION_MAX_LENGTH)!,
            Description = Truncate(entry.Description, UserJob.DESCRIPTION_MAX_LENGTH),
            Status = status,
            Reason = Truncate(entry.Reason, UserJob.REASON_MAX_LENGTH),
            ConfidenceScore = entry.ConfidenceScore,
            ShouldApply = status is JobStatus.Applied or JobStatus.ManualPending,
            AiMessage = Truncate(entry.AiMessage, UserJob.AI_MESSAGE_MAX_LENGTH),
            KeyMatchingSkills = Truncate(entry.KeyMatchingSkills, UserJob.SKILLS_MAX_LENGTH),
            MissingRequirements = Truncate(entry.MissingRequirements, UserJob.SKILLS_MAX_LENGTH),
            FoundAt = entry.AnalyzedAt,
            AnalyzedAt = entry.AnalyzedAt,
            AppliedAt = entry.AppliedAt,
            UpdatedAt = entry.AppliedAt ?? entry.AnalyzedAt
        };
    }

    internal static JobHistoryEntry ToEntry(UserJob job) => new()
    {
        Id = checked((int)job.UserJobId),
        JobUrl = job.JobUrl,
        Title = job.Title,
        Company = job.Company,
        Location = job.Location,
        Description = job.Description,
        Status = ToLocalStatus(job.Status),
        Reason = job.Reason,
        ConfidenceScore = job.ConfidenceScore,
        AiMessage = job.AiMessage,
        KeyMatchingSkills = job.KeyMatchingSkills,
        MissingRequirements = job.MissingRequirements,
        AnalyzedAt = job.AnalyzedAt ?? job.FoundAt,
        AppliedAt = job.AppliedAt
    };

    /// <summary>The local bot writes <see cref="ApplicationStatus"/> names; anything else is a bug.</summary>
    internal static JobStatus ParseStatus(string status) =>
        Enum.TryParse<ApplicationStatus>(status, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed) && !int.TryParse(status, out _)
            ? parsed switch
            {
                ApplicationStatus.Applied => JobStatus.Applied,
                ApplicationStatus.Skipped => JobStatus.ManualPending,
                ApplicationStatus.Failed => JobStatus.Failed,
                _ => JobStatus.Incompatible
            }
            : throw new ArgumentException($"Unknown job status '{status}'.", nameof(status));

    /// <summary>Back to the local names (ManualPending = Skipped); the SaaS-only statuses keep their own name.</summary>
    internal static string ToLocalStatus(JobStatus status) => status switch
    {
        JobStatus.Applied => nameof(ApplicationStatus.Applied),
        JobStatus.ManualPending => nameof(ApplicationStatus.Skipped),
        JobStatus.Failed => nameof(ApplicationStatus.Failed),
        JobStatus.Incompatible => nameof(ApplicationStatus.Incompatible),
        _ => status.ToString()
    };

    private static string? Truncate(string? value, int maxLength) =>
        value is null || value.Length <= maxLength ? value : value[..maxLength];
}
