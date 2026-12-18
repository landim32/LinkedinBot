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

    /// <summary>
    /// Replaces only the storage state (and its expiry and cookie count) of the current user's session, and only if
    /// that session is still <paramref name="version"/>: one atomic statement, so a change the user makes at the same
    /// time wins. Never inserts, never touches the e-mail/password. Returns false when the session no longer exists or
    /// was changed since <paramref name="version"/> (nothing is written then).
    /// </summary>
    Task<bool> TryUpdateStorageStateAsync(LinkedInSessionVersion version, string encryptedStorageState, DateTime? expiresAt, int cookieCount);

    /// <summary>Deletes a session read through <see cref="GetAsync"/>.</summary>
    Task DeleteAsync(LinkedInSession session);
}
