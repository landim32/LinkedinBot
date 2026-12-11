using LinkedinBot.DTO.Jobs;

namespace LinkedinBot.Domain.Saas.Services.Interfaces;

/// <summary>The current user's jobs and their status flow, as seen from the panel (read only).</summary>
public interface IJobService
{
    /// <exception cref="LinkedinBot.DTO.Exceptions.ValidationException">Invalid status, page or page size.</exception>
    Task<PagedResultInfo<UserJobInfo>> ListAsync(JobQueryInfo query);

    /// <exception cref="LinkedinBot.DTO.Exceptions.NotFoundException">Not found for the current user (404, never revealed).</exception>
    Task<UserJobDetailInfo> GetAsync(long userJobId);
}
