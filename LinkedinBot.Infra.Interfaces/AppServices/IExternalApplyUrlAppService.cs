using LinkedinBot.DTO.Models;
using Microsoft.Playwright;

namespace LinkedinBot.Infra.Interfaces.AppServices;

/// <summary>Cloud bot: reads the address of a job applied to on the employer's own site.</summary>
public interface IExternalApplyUrlAppService
{
    /// <summary>
    /// The first address outside LinkedIn that the job's apply button leads to, or null when it could not be read.
    /// Nothing is filled or sent on the employer's site. Only cancellation is thrown.
    /// </summary>
    Task<string?> GetApplyUrlAsync(IPage page, JobListing job, CancellationToken cancellationToken);
}
