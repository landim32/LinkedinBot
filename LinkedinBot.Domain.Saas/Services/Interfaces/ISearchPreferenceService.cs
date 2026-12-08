using LinkedinBot.DTO.SearchPreferences;

namespace LinkedinBot.Domain.Saas.Services.Interfaces;

/// <summary>The current user's job searches (max <see cref="Validators.SearchPreferenceValidator.MaxPerUser"/>).</summary>
public interface ISearchPreferenceService
{
    Task<IReadOnlyList<SearchPreferenceInfo>> ListAsync();

    /// <exception cref="LinkedinBot.DTO.Exceptions.NotFoundException">Not found for the current user.</exception>
    Task<SearchPreferenceInfo> GetAsync(Guid id);

    Task<SearchPreferenceInfo> CreateAsync(SearchPreferenceInsertInfo info);
    Task<SearchPreferenceInfo> UpdateAsync(Guid id, SearchPreferenceInsertInfo info);
    Task DeleteAsync(Guid id);
}
