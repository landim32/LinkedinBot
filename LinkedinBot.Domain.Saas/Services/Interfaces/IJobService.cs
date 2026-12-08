using LinkedinBot.DTO.Jobs;

namespace LinkedinBot.Domain.Saas.Services.Interfaces;

/// <summary>The current user's jobs, as seen from the panel / extension.</summary>
public interface IJobService
{
    Task<PagedResult<UserJobInfo>> ListAsync(JobQueryInfo query);

    /// <exception cref="LinkedinBot.DTO.Exceptions.NotFoundException">Not found for the current user.</exception>
    Task<UserJobDetailInfo> GetAsync(int id);
}
