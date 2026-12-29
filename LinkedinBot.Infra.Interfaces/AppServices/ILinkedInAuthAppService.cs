using LinkedinBot.DTO.Models;
using Microsoft.Playwright;

namespace LinkedinBot.Infra.Interfaces.AppServices;

public interface ILinkedInAuthAppService
{
    Task EnsureLoggedInAsync(IPage page);

    /// <summary>
    /// Cloud bot: reaches the feed, or logs in with the stored credentials submitting the form at most once. Never
    /// waits for a verification nor saves screenshots; only cancellation is thrown.
    /// </summary>
    Task<LinkedInAccess> TryLogInAsync(IPage page, CancellationToken cancellationToken);
}
