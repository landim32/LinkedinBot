using LinkedinBot.DTO.Models;
using Microsoft.Playwright;

namespace LinkedinBot.Infra.Interfaces.AppServices;

public interface ILinkedInApplyAppService
{
    Task<bool> ApplyToJobAsync(IPage page, JobListing job, Func<int, bool>? onUnrecognizedAction = null);

    /// <summary>
    /// Same flow without anyone to ask, telling what happened: never pauses and never throws because of the form.
    /// <see cref="OperationCanceledException"/> propagates.
    /// </summary>
    Task<EasyApplyResult> TryApplyAsync(IPage page, JobListing job);
}
