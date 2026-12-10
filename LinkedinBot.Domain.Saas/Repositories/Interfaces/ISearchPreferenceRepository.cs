using LinkedinBot.Domain.Saas.Models;

namespace LinkedinBot.Domain.Saas.Repositories.Interfaces;

/// <summary>
/// Search preferences of the current user: reads only see the current user's rows (global query filter), so
/// another user's id is simply not found. Writes without a current user throw UnauthorizedException.
/// </summary>
public interface ISearchPreferenceRepository
{
    /// <summary>The current user's searches, oldest first.</summary>
    Task<List<SearchPreference>> ListAsync();

    /// <summary>Null when it does not exist or belongs to another user.</summary>
    Task<SearchPreference?> GetByIdAsync(long searchPreferenceId);

    /// <summary>
    /// Inserts for the current user (sets <see cref="SearchPreference.UserId"/> and fills the id) only if the user
    /// has fewer than <paramref name="maxPerUser"/> searches. The count and the insert run in one serializable
    /// transaction, so concurrent requests cannot go past the limit. Returns false when the limit was reached.
    /// </summary>
    Task<bool> InsertWithinLimitAsync(SearchPreference preference, int maxPerUser);

    /// <summary>Saves a preference read through <see cref="GetByIdAsync"/>.</summary>
    Task UpdateAsync(SearchPreference preference);

    /// <summary>Deletes a preference read through <see cref="GetByIdAsync"/>.</summary>
    Task DeleteAsync(SearchPreference preference);
}
