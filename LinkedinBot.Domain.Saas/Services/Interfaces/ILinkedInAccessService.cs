using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.DTO.Models;

namespace LinkedinBot.Domain.Saas.Services.Interfaces;

/// <summary>What a cloud run found out about the current user's LinkedIn access.</summary>
public interface ILinkedInAccessService
{
    /// <summary>
    /// Counts or records what the run saw, for the session it started with. Returns the reason of the run, or null
    /// when the access is confirmed.
    /// </summary>
    Task<string?> ReportAsync(LinkedInAccess access, LinkedInSessionVersion? version);
}
