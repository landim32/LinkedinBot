using LinkedinBot.Domain.Services.Interfaces;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Constants;
using LinkedinBot.Infra.Forms;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;

namespace LinkedinBot.Infra.AppServices;

/// <inheritdoc cref="IExternalApplyAppService" />
public class ExternalApplyAppService : IExternalApplyAppService
{
    private readonly IBrowserAppService _browser;
    private readonly ILogger<ExternalApplyAppService> _logger;
    private readonly FormFieldFiller _filler;
    private readonly bool _assistedFillEnabled;
    private readonly int _maxPages;

    public ExternalApplyAppService(
        IBrowserAppService browser,
        IChatGptService chatGptService,
        IOptions<JobSearchSettings> settings,
        ILogger<ExternalApplyAppService> logger)
    {
        _browser = browser;
        _logger = logger;
        _filler = new FormFieldFiller(chatGptService, logger);
        _assistedFillEnabled = settings.Value.ExternalAssistedFill;
        _maxPages = settings.Value.MaxFormSteps;
    }

    public async Task<ExternalApplySession?> PrepareApplicationAsync(
        IPage linkedInPage,
        JobListing job,
        CancellationToken cancellationToken = default)
    {
        IPage? tab = null;

        try
        {
            tab = await OpenDestinationAsync(linkedInPage, job, cancellationToken);
            if (tab is null)
            {
                _logger.LogWarning("Could not reach an external destination for: {Title} at {Company}",
                    job.Title, job.Company);
                return null;
            }

            job.ExternalApplyUrl = tab.Url;

            var session = new ExternalApplySession
            {
                Job = job,
                DestinationUrl = tab.Url,
                OpenedAt = DateTime.UtcNow
            };

            if (_assistedFillEnabled)
                await FillAcrossNavigationsAsync(tab, session, cancellationToken);
            else
                _logger.LogInformation("Assisted fill disabled by configuration; tab left as opened");

            _logger.LogInformation(
                "Prepared external application for {Title} at {Company}: {Filled} field(s) filled, " +
                "{Skipped} left alone, {Failed} failed, {Blocked} blocked by policy across {Pages} page(s)",
                job.Title, job.Company, session.Fill.Filled, session.Fill.SkippedUnmappable,
                session.Fill.Failed, session.Fill.BlockedByPolicy, session.PagesFilled);

            return session;
        }
        catch (OperationCanceledException)
        {
            // The tab stays open on purpose — it may already hold work the human wants.
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error preparing external application for: {Title}", job.Title);
            return null;
        }
        finally
        {
            // Never close the assisted tab, on any path (FR-016).
            await ReturnToPostingAsync(linkedInPage, job);
        }
    }

    /// <summary>
    /// Clicks LinkedIn's apply button and captures the employer page. LinkedIn normally opens it
    /// itself via target="_blank"; the fallback covers postings that navigate in place instead.
    /// </summary>
    private async Task<IPage?> OpenDestinationAsync(
        IPage linkedInPage, JobListing job, CancellationToken cancellationToken)
    {
        await linkedInPage.GotoAsync(job.JobUrl, new PageGotoOptions
        {
            WaitUntil = WaitUntilState.DOMContentLoaded,
            Timeout = 30000
        });

        await Task.Delay(Random.Shared.Next(1500, 3000), cancellationToken);

        var applyButton = linkedInPage.Locator(Selectors.EasyApplyButton);
        if (await applyButton.CountAsync() == 0)
        {
            _logger.LogWarning("No apply button on posting: {Title}", job.Title);
            return null;
        }

        var linkedInUrlBefore = linkedInPage.Url;

        try
        {
            return await _browser.CaptureNewTabAsync(
                async () => await applyButton.First.ClickAsync(),
                timeoutMs: 15000);
        }
        catch (TimeoutException)
        {
            _logger.LogDebug("No new tab appeared; checking whether the LinkedIn tab navigated instead");
        }
        catch (PlaywrightException ex)
        {
            _logger.LogDebug(ex, "Tab capture failed; checking for same-tab navigation");
        }

        // Fallback: LinkedIn navigated in place. Recover the destination, restore the LinkedIn tab,
        // and open the employer page in a deliberate new tab so FR-008 still holds.
        await Task.Delay(2000, cancellationToken);
        var currentUrl = linkedInPage.Url;

        if (!string.Equals(currentUrl, linkedInUrlBefore, StringComparison.Ordinal)
            && !currentUrl.Contains("linkedin.com", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogInformation("Apply navigated in place to {Url}; reopening it in its own tab", currentUrl);

            await linkedInPage.GotoAsync(job.JobUrl, new PageGotoOptions
            {
                WaitUntil = WaitUntilState.DOMContentLoaded,
                Timeout = 30000
            });

            return await _browser.OpenTabAsync(currentUrl);
        }

        return null;
    }

    /// <summary>
    /// Fills the page as opened, then again after each navigation the site performs on its own
    /// (cookie walls, SSO bounces, wizards that auto-advance). Capped by MaxFormSteps.
    /// </summary>
    private async Task FillAcrossNavigationsAsync(
        IPage tab, ExternalApplySession session, CancellationToken cancellationToken)
    {
        var lastUrl = string.Empty;

        for (var pass = 0; pass < _maxPages; pass++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (tab.IsClosed)
            {
                _logger.LogInformation("Assisted tab was closed by the human; stopping fill");
                return;
            }

            try
            {
                await tab.WaitForLoadStateAsync(LoadState.DOMContentLoaded,
                    new PageWaitForLoadStateOptions { Timeout = 15000 });
            }
            catch (TimeoutException)
            {
                _logger.LogDebug("Page did not settle within timeout; filling what is present");
            }

            await Task.Delay(1500, cancellationToken);

            var currentUrl = tab.Url;
            if (string.Equals(currentUrl, lastUrl, StringComparison.Ordinal))
            {
                // Nothing navigated since the last pass — the page is stable, we are done.
                return;
            }

            lastUrl = currentUrl;

            _logger.LogInformation("Assisted fill pass {Pass} on {Url}", pass + 1, currentUrl);

            var container = tab.Locator(Selectors.ExternalForm.Container);
            var result = await _filler.FillAsync(container, InteractionPolicy.FillOnly);

            session.Fill.Add(result);
            session.PagesFilled++;

            if (result.Filled == 0 && result.SkippedUnmappable == 0 && result.Failed == 0)
            {
                _logger.LogInformation("No fillable fields found on {Url}", currentUrl);
                return;
            }
        }

        _logger.LogInformation("Reached the {Max}-page assisted fill cap", _maxPages);
    }

    /// <summary>
    /// Returns the LinkedIn tab to the posting so the caller's loop continues from a known state.
    /// </summary>
    private async Task ReturnToPostingAsync(IPage linkedInPage, JobListing job)
    {
        try
        {
            if (linkedInPage.IsClosed)
                return;

            if (!linkedInPage.Url.Contains("linkedin.com", StringComparison.OrdinalIgnoreCase))
            {
                await linkedInPage.GotoAsync(job.JobUrl, new PageGotoOptions
                {
                    WaitUntil = WaitUntilState.DOMContentLoaded,
                    Timeout = 30000
                });
            }

            await linkedInPage.BringToFrontAsync();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Could not restore the LinkedIn tab");
        }
    }
}
