using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using LinkedinBot.Infra.Saas.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LinkedinBot.Infra.Saas.Repositories;

/// <summary>
/// The local bot's job history contract over the SaaS jobs of the current user: reads are filtered by the
/// DbContext global query filter and writes always set the owner (never saved without a user).
/// </summary>
public class SaasJobHistoryRepository : IJobHistoryAppService
{
    private readonly SaasDbContext _context;
    private readonly ILogger<SaasJobHistoryRepository> _logger;

    public SaasJobHistoryRepository(SaasDbContext context, ILogger<SaasJobHistoryRepository> logger)
    {
        _context = context;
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
        var userId = _context.CurrentUserId;
        if (userId <= 0)
            throw new InvalidOperationException("A job cannot be saved without a current user.");

        var job = ToUserJob(entry, userId);
        _context.UserJobs.Add(job);
        await _context.SaveChangesAsync();
        entry.Id = checked((int)job.UserJobId);
        _logger.LogDebug("Saved job history entry for: {Url}", entry.JobUrl);
    }

    public async Task<List<JobHistoryEntry>> GetHistoryAsync()
    {
        var jobs = await _context.UserJobs.AsNoTracking().OrderByDescending(e => e.AnalyzedAt).ToListAsync();
        return jobs.Select(ToEntry).ToList();
    }

    internal static UserJob ToUserJob(JobHistoryEntry entry, long userId) => new()
    {
        UserId = userId,
        JobUrl = Truncate(entry.JobUrl, UserJob.JOB_URL_MAX_LENGTH)!,
        Title = Truncate(entry.Title, UserJob.TITLE_MAX_LENGTH)!,
        Company = Truncate(entry.Company, UserJob.COMPANY_MAX_LENGTH)!,
        Location = Truncate(entry.Location, UserJob.LOCATION_MAX_LENGTH)!,
        Description = Truncate(entry.Description, UserJob.DESCRIPTION_MAX_LENGTH),
        Status = ParseStatus(entry.Status),
        Reason = Truncate(entry.Reason, UserJob.REASON_MAX_LENGTH),
        ConfidenceScore = entry.ConfidenceScore,
        AiMessage = Truncate(entry.AiMessage, UserJob.AI_MESSAGE_MAX_LENGTH),
        KeyMatchingSkills = Truncate(entry.KeyMatchingSkills, UserJob.SKILLS_MAX_LENGTH),
        MissingRequirements = Truncate(entry.MissingRequirements, UserJob.SKILLS_MAX_LENGTH),
        AnalyzedAt = entry.AnalyzedAt,
        AppliedAt = entry.AppliedAt
    };

    internal static JobHistoryEntry ToEntry(UserJob job) => new()
    {
        Id = checked((int)job.UserJobId),
        JobUrl = job.JobUrl,
        Title = job.Title,
        Company = job.Company,
        Location = job.Location,
        Description = job.Description,
        Status = job.Status.ToString(),
        Reason = job.Reason,
        ConfidenceScore = job.ConfidenceScore,
        AiMessage = job.AiMessage,
        KeyMatchingSkills = job.KeyMatchingSkills,
        MissingRequirements = job.MissingRequirements,
        AnalyzedAt = job.AnalyzedAt,
        AppliedAt = job.AppliedAt
    };

    /// <summary>The local bot writes <see cref="ApplicationStatus"/> names; anything else is a bug.</summary>
    internal static ApplicationStatus ParseStatus(string status) =>
        Enum.TryParse<ApplicationStatus>(status, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed)
            ? parsed
            : throw new ArgumentException($"Unknown job status '{status}'.", nameof(status));

    private static string? Truncate(string? value, int maxLength) =>
        value is null || value.Length <= maxLength ? value : value[..maxLength];
}
