using LinkedinBot.DTO.Models;
using Microsoft.Playwright;

namespace LinkedinBot.Infra.Interfaces.AppServices;

/// <summary>
/// Prepares an application on an employer's own career site: opens it in its own tab, pre-fills what
/// it can, and hands it to the human. It never activates a button and never submits.
/// </summary>
public interface IExternalApplyAppService
{
    /// <summary>
    /// Opens the employer destination for <paramref name="job"/> in a new tab and fills it.
    /// Returns null when no destination could be reached; leaves no orphan tab in that case.
    /// The assisted tab is always left open, including on failure and cancellation.
    /// </summary>
    Task<ExternalApplySession?> PrepareApplicationAsync(
        IPage linkedInPage,
        JobListing job,
        CancellationToken cancellationToken = default);
}
