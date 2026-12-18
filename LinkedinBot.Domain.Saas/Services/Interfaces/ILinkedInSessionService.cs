using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.DTO.LinkedInSessions;

namespace LinkedinBot.Domain.Saas.Services.Interfaces;

/// <summary>
/// The current user's LinkedIn session for the cloud bot. Preferred: a Playwright storage state (cookies), so no
/// password is stored; storing e-mail/password is optional. No session → NotFoundException (404).
/// </summary>
public interface ILinkedInSessionService
{
    Task<LinkedInSessionInfo> GetAsync();

    /// <summary>
    /// Accepts a Playwright storage state (<c>{ "cookies": [...], "origins": [...] }</c>) read from
    /// <paramref name="content"/> with a hard limit (never buffers more than the limit). Keeps only *.linkedin.com
    /// cookies/origins (data minimization) and requires the li_at login cookie. Too large → 413; not a storage
    /// state, no li_at or already expired → 400.
    /// </summary>
    Task<LinkedInSessionInfo> SaveStorageStateAsync(Stream content, CancellationToken cancellationToken = default);

    /// <summary>Invalid input → ValidationException (400).</summary>
    Task<LinkedInSessionInfo> SaveCredentialsAsync(LinkedInCredentialsInfo info);

    /// <summary>Removes only the e-mail/password. No credentials → 404.</summary>
    Task DeleteCredentialsAsync();

    /// <summary>Disconnects: removes the storage state and the credentials.</summary>
    Task DeleteAsync();

    /// <summary>
    /// For the cloud bot: the session as the user left it (see <see cref="LinkedInSessionVersion"/>), read before the
    /// run takes its cookies. Null when the user has no session.
    /// </summary>
    Task<LinkedInSessionVersion?> GetVersionAsync();

    /// <summary>
    /// For the cloud bot: keeps the cookies a run refreshed, same limits, filter and encryption as
    /// <see cref="SaveStorageStateAsync"/>, but only if the session is still <paramref name="version"/>. Never creates
    /// a session and never changes the credentials. Returns false when the user disconnected, replaced or edited the
    /// session meanwhile: the refreshed cookies are discarded and the user's change stands.
    /// </summary>
    Task<bool> TryRefreshStorageStateAsync(LinkedInSessionVersion version, Stream content, CancellationToken cancellationToken = default);

    /// <summary>For the cloud bot: the decrypted storage state, or null when missing or no longer decryptable.</summary>
    Task<string?> GetStorageStateAsync();

    /// <summary>For the cloud bot: the decrypted credentials, or null when missing or no longer decryptable.</summary>
    Task<LinkedInCredentials?> GetCredentialsAsync();
}
