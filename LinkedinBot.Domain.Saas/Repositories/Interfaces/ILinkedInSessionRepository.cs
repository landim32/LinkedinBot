using LinkedinBot.Domain.Saas.Models;

namespace LinkedinBot.Domain.Saas.Repositories.Interfaces;

/// <summary>
/// The current user's LinkedIn session: reads only see the current user's row (global query filter). Writes without
/// a current user throw UnauthorizedException.
/// </summary>
public interface ILinkedInSessionRepository
{
    /// <summary>Null when the current user has no session.</summary>
    Task<LinkedInSession?> GetAsync();

    /// <summary>
    /// Inserts the current user's session (sets <see cref="LinkedInSession.UserId"/> and fills the id). One per user
    /// (unique index): a concurrent first save that loses throws ConflictException (409).
    /// </summary>
    Task InsertAsync(LinkedInSession session);

    /// <summary>Saves a session read through <see cref="GetAsync"/>.</summary>
    Task UpdateAsync(LinkedInSession session);

    /// <summary>Deletes a session read through <see cref="GetAsync"/>.</summary>
    Task DeleteAsync(LinkedInSession session);
}
