using LinkedinBot.DTO.LinkedInSessions;
using LinkedinBot.DTO.Models;

namespace LinkedinBot.Domain.Saas.Services.Interfaces;

/// <summary>
/// The current user's LinkedIn session for the cloud bot. Preferred: a Playwright storage state (cookies),
/// so no password is stored; storing e-mail/password is optional.
/// </summary>
public interface ILinkedInSessionService
{
    Task<LinkedInSessionStatus> GetStatusAsync();

    /// <summary>
    /// Accepts a Playwright storage state ({ cookies: [...], origins: [...] }), keeps only LinkedIn cookies and
    /// origins (data minimization) and requires the li_at auth cookie.
    /// </summary>
    Task<LinkedInSessionStatus> SaveStorageStateAsync(Stream content, long? contentLength, CancellationToken cancellationToken = default);

    Task<LinkedInSessionStatus> SaveCredentialsAsync(LinkedInCredentialsInfo info);
    Task DeleteCredentialsAsync();

    /// <summary>Disconnects: removes cookies and credentials.</summary>
    Task DeleteAsync();
}
