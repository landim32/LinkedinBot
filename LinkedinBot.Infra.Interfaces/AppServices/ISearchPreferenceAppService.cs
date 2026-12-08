using LinkedinBot.DTO.Models;

namespace LinkedinBot.Infra.Interfaces.AppServices;

/// <summary>SaaS: search preferences of the current user (all operations are scoped to that user).</summary>
public interface ISearchPreferenceAppService
{
    Task<List<SearchPreference>> ListAsync();
    Task<SearchPreference?> GetAsync(Guid id);
    Task<int> CountAsync();
    Task AddAsync(SearchPreference preference);
    Task UpdateAsync(SearchPreference preference);
    Task DeleteAsync(SearchPreference preference);
}
