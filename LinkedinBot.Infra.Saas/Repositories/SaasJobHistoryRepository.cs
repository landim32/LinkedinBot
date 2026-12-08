using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using LinkedinBot.Infra.Saas.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LinkedinBot.Infra.Saas.Repositories;

/// <summary>
/// The local bot's job history contract over the SaaS jobs of the current user (reads are filtered by the
/// DbContext global query filter). Entries are stored as <see cref="UserJob"/>, the local status mapped to the
/// SaaS flow (<see cref="UserJob.FromLegacyStatus"/>). The cloud bot uses <see cref="IUserJobAppService"/> instead.
/// </summary>
public class SaasJobHistoryRepository : IJobHistoryAppService
{
    private readonly SaasDbContext _context;
    private readonly IUserJobAppService _jobs;
    private readonly ILogger<SaasJobHistoryRepository> _logger;

    public SaasJobHistoryRepository(
        SaasDbContext context,
        IUserJobAppService jobs,
        ILogger<SaasJobHistoryRepository> logger)
    {
        _context = context;
        _jobs = jobs;
        _logger = logger;
    }

    public async Task LoadAsync()
    {
        await _context.Database.MigrateAsync();
        _logger.LogInformation("SaaS database ready.");
    }

    public bool IsJobAnalyzed(string jobUrl) =>
        _context.JobHistory.Any(e => e.JobUrl == jobUrl);

    public async Task SaveJobResultAsync(JobHistoryEntry entry)
    {
        var now = DateTime.UtcNow;
        var job = new UserJob
        {
            JobUrl = entry.JobUrl,
            Title = entry.Title,
            Company = entry.Company,
            Location = entry.Location,
            Description = entry.Description,
            JobStatus = UserJob.FromLegacyStatus(entry.Status),
            Reason = entry.Reason,
            ConfidenceScore = entry.ConfidenceScore,
            AiMessage = entry.AiMessage,
            KeyMatchingSkills = entry.KeyMatchingSkills,
            MissingRequirements = entry.MissingRequirements,
            AnalyzedAt = entry.AnalyzedAt,
            AppliedAt = entry.AppliedAt,
            FoundAt = entry.AnalyzedAt,
            UpdatedAt = now
        };

        await _jobs.AddAsync(job, new JobStatusTransition
        {
            ToStatus = job.JobStatus,
            Reason = entry.Reason,
            Score = entry.ConfidenceScore,
            At = now
        });
        entry.Id = job.Id;
        _logger.LogDebug("Saved job history entry for: {Url}", entry.JobUrl);
    }

    public async Task<List<JobHistoryEntry>> GetHistoryAsync() =>
        (await _context.JobHistory.OrderByDescending(e => e.AnalyzedAt).ToListAsync()).Cast<JobHistoryEntry>().ToList();
}
