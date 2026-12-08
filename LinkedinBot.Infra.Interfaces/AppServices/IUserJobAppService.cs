using LinkedinBot.DTO.Models;

namespace LinkedinBot.Infra.Interfaces.AppServices;

/// <summary>SaaS: the current user's tracked jobs and their status transitions (tenant-filtered).</summary>
public interface IUserJobAppService
{
    Task<UserJob?> GetAsync(int id);
    Task<UserJob?> GetByUrlAsync(string jobUrl);

    /// <summary>Adds the job (owned by the current user) with its first transition, atomically.</summary>
    Task AddAsync(UserJob job, JobStatusTransition firstTransition);

    /// <summary>Saves the job changes and the transition, atomically.</summary>
    Task UpdateAsync(UserJob job, JobStatusTransition transition);

    /// <summary>Most recently updated first. Null/empty filters = all.</summary>
    Task<(List<UserJob> Items, int Total)> ListAsync(
        IReadOnlyCollection<JobStatus>? statuses, Guid? searchPreferenceId, int skip, int take);

    /// <summary>Oldest first.</summary>
    Task<List<JobStatusTransition>> ListTransitionsAsync(int jobId);
}
