using LinkedinBot.DTO.SearchPreferences;

namespace LinkedinBot.Domain.Saas.Services.Interfaces;

/// <summary>
/// CRUD of the logged-in user's job searches (up to <see cref="Models.SearchPreference.MAX_PER_USER"/>).
/// Another user's search is reported as not found (NotFoundException → 404).
/// </summary>
public interface ISearchPreferenceService
{
    Task<IReadOnlyList<SearchPreferenceInfo>> ListAsync();

    Task<SearchPreferenceInfo> GetAsync(long searchPreferenceId);

    /// <summary>Invalid input → ValidationException (400); limit reached → ConflictException (409).</summary>
    Task<SearchPreferenceInfo> CreateAsync(SearchPreferenceInsertInfo info);

    Task<SearchPreferenceInfo> UpdateAsync(long searchPreferenceId, SearchPreferenceInsertInfo info);

    Task DeleteAsync(long searchPreferenceId);
}
