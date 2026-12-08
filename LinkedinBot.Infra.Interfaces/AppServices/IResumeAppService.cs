using LinkedinBot.DTO.Models;

namespace LinkedinBot.Infra.Interfaces.AppServices;

/// <summary>SaaS: the current user's resume metadata/text (all operations scoped to that user).</summary>
public interface IResumeAppService
{
    Task<UserResume?> GetAsync();
    Task AddAsync(UserResume resume);
    Task UpdateAsync(UserResume resume);
    Task DeleteAsync(UserResume resume);
}
