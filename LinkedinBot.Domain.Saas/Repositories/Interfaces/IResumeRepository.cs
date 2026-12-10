using LinkedinBot.Domain.Saas.Models;

namespace LinkedinBot.Domain.Saas.Repositories.Interfaces;

/// <summary>
/// The current user's resume: reads only see the current user's row (global query filter). Writes without a
/// current user throw UnauthorizedException.
/// </summary>
public interface IResumeRepository
{
    /// <summary>Null when the current user has no resume.</summary>
    Task<UserResume?> GetAsync();

    /// <summary>
    /// Inserts the current user's resume (sets <see cref="UserResume.UserId"/> and fills the id). One resume per user
    /// (unique index): a concurrent first upload that loses throws ConflictException (409).
    /// </summary>
    Task InsertAsync(UserResume resume);

    /// <summary>Saves a resume read through <see cref="GetAsync"/>.</summary>
    Task UpdateAsync(UserResume resume);

    /// <summary>Deletes a resume read through <see cref="GetAsync"/>.</summary>
    Task DeleteAsync(UserResume resume);
}
