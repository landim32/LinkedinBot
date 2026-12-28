using LinkedinBot.DTO.Models;
using Microsoft.Playwright;

namespace LinkedinBot.Infra.Interfaces.AppServices;

public interface ILinkedInSearchAppService
{
    Task<List<JobListing>> CollectJobsAsync(IPage page);
    /// <summary>
    /// The same search without the Easy Apply filter, giving one job at a time so the caller can stop early. Jobs
    /// <paramref name="shouldSkip"/> accepts are not opened; once <paramref name="shouldStop"/>
    /// is true no other card nor page is opened. Saves no diagnostics when nothing is found.
    /// </summary>
    IAsyncEnumerable<JobListing> CollectAllKindsAsync(IPage page, int maxPages, Func<string, Task<bool>> shouldSkip,
        Func<bool> shouldStop, CancellationToken cancellationToken);

    /// <summary>Hides the job on LinkedIn when its card is on the current page; otherwise does nothing.</summary>
    Task DismissJobAsync(IPage page, string jobUrl);
}
