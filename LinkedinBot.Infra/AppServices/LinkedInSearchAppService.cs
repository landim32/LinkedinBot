using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using System.Web;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Constants;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;

namespace LinkedinBot.Infra.AppServices;

public class LinkedInSearchAppService : ILinkedInSearchAppService
{
    private readonly JobSearchSettings _settings;
    private readonly ILogger<LinkedInSearchAppService> _logger;

    /// <summary>Pauses (milliseconds) of the anti-automation pacing and of page loading; tests shorten them.</summary>
    internal Func<int, Task> Pause { get; set; } = milliseconds => Task.Delay(milliseconds);

    /// <summary>Waits for the apply button before giving up (the panel renders it after the title).</summary>
    private const int APPLY_BUTTON_CHECKS = 7;

    private readonly bool _saveDiagnostics;

    public LinkedInSearchAppService(IOptions<JobSearchSettings> settings, IOptions<BrowserSettings> browserSettings,
        ILogger<LinkedInSearchAppService> logger)
    {
        _settings = settings.Value;
        _saveDiagnostics = browserSettings.Value.SaveDiagnostics;
        _logger = logger;
    }

    public async Task<List<JobListing>> CollectJobsAsync(IPage page)
    {
        if (!await OpenSearchAsync(page, BuildSearchUrl(_settings.EasyApply)))
        {
            // The files hold the user's page: off with Browser:SaveDiagnostics=false (required by the CloudWorker).
            if (!_saveDiagnostics)
            {
                _logger.LogWarning("No job cards found on the search page. Current URL: {Url}",
                    LogSafe.UrlWithoutQuery(page.Url));
                return new List<JobListing>();
            }

            var screenshotPath = Path.GetFullPath(
                Path.Combine("debug", $"no-job-cards-{DateTime.Now:yyyyMMdd-HHmmss}.png"));
            Directory.CreateDirectory(Path.GetDirectoryName(screenshotPath)!);
            await page.ScreenshotAsync(new PageScreenshotOptions { Path = screenshotPath, FullPage = true });
            await File.WriteAllTextAsync(Path.ChangeExtension(screenshotPath, ".html"), await page.ContentAsync());

            _logger.LogWarning(
                "No job cards found on the search page. Current URL: {Url} | Title: {Title} | Screenshot: {Screenshot}",
                LogSafe.UrlWithoutQuery(page.Url), await page.TitleAsync(), screenshotPath);
            return new List<JobListing>();
        }

        await Pause(2000);

        var jobs = new List<JobListing>();
        var processedJobUrls = new HashSet<string>();
        var currentPage = 1;

        while (jobs.Count < _settings.MaxApplicationsPerRun)
        {
            _logger.LogInformation("Processing search results page {Page}...", currentPage);

            await foreach (var job in ScrapeCurrentPageAsync(page, processedJobUrls, null, null, CancellationToken.None))
                jobs.Add(job);

            _logger.LogInformation("Collected {Count} jobs so far (page {Page})", jobs.Count, currentPage);

            if (!await GoToNextPageAsync(page, currentPage))
                break;

            currentPage++;
            await Pause(Random.Shared.Next(2000, 4000));
        }

        _logger.LogInformation("Total jobs collected: {Count}", jobs.Count);
        return jobs;
    }

    public async IAsyncEnumerable<JobListing> CollectAllKindsAsync(IPage page, int maxPages,
        Func<string, Task<bool>> shouldSkip, Func<bool> shouldStop, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!await OpenSearchAsync(page, BuildSearchUrl(easyApplyOnly: false)))
        {
            // No screenshot nor HTML here: the page belongs to the user's account.
            _logger.LogWarning("No job cards found on the search without the Easy Apply filter.");
            yield break;
        }

        await Pause(2000);
        var processedJobUrls = new HashSet<string>();

        for (var currentPage = 1; currentPage <= maxPages; currentPage++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _logger.LogInformation("Processing search results page {Page} (all kinds)...", currentPage);

            await foreach (var job in ScrapeCurrentPageAsync(page, processedJobUrls, shouldSkip, shouldStop, cancellationToken))
                yield return job;

            if (currentPage == maxPages || shouldStop() || !await GoToNextPageAsync(page, currentPage))
                break;

            await Pause(Random.Shared.Next(2000, 4000));
        }
    }

    /// <summary>Opens the search and waits for its job cards; false when none shows up.</summary>
    private async Task<bool> OpenSearchAsync(IPage page, string url)
    {
        _logger.LogInformation("Navigating to job search: {Url}", url);

        await page.GotoAsync(url, new PageGotoOptions
        {
            WaitUntil = WaitUntilState.DOMContentLoaded,
            Timeout = 30000
        });

        try
        {
            await page.WaitForSelectorAsync(Selectors.JobCardContainer, new PageWaitForSelectorOptions
            {
                Timeout = 15000,
                State = WaitForSelectorState.Visible
            });
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    private async IAsyncEnumerable<JobListing> ScrapeCurrentPageAsync(IPage page, HashSet<string> processedUrls,
        Func<string, Task<bool>>? shouldSkip, Func<bool>? shouldStop, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        _logger.LogInformation("Waiting for job list to load...");
        await Pause(3000);

        await LoadAllJobCardsAsync(page);

        var jobCards = page.Locator(Selectors.JobCardContainer);
        var count = await jobCards.CountAsync();
        _logger.LogInformation("Found {Count} job cards on current page", count);

        for (var i = 0; i < count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (shouldStop?.Invoke() == true)
                yield break;

            JobListing? job = null;
            try
            {
                var card = jobCards.Nth(i);
                var componentKey = await card.GetAttributeAsync("componentkey") ?? string.Empty;
                var jobId = componentKey.Replace(Selectors.JobCardComponentKeyPrefix, string.Empty);
                if (string.IsNullOrWhiteSpace(jobId))
                    continue;

                var jobUrl = $"https://www.linkedin.com/jobs/view/{jobId}/";
                if (!processedUrls.Add(jobUrl))
                    continue;
                if (shouldSkip is not null && await shouldSkip(jobUrl))
                    continue;

                await card.ScrollIntoViewIfNeededAsync();
                await card.ClickAsync();

                // Wait until the detail panel shows this job
                await page.WaitForSelectorAsync(
                    $"{Selectors.JobDetailsPanel} a[href*='/jobs/view/{jobId}/']",
                    new PageWaitForSelectorOptions { Timeout = 10000, State = WaitForSelectorState.Attached });
                await Pause(Random.Shared.Next(1500, 3000));

                job = await ScrapeJobDetailsAsync(page, jobUrl);
                if (job is not null)
                {
                    _logger.LogDebug("Scraped: {Title} at {Company}", job.Title, job.Company);
                }
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning(LogSafe.Of(ex), "Failed to scrape job card {Index}", i);
            }

            if (job is not null)
                yield return job;
        }
    }

    private async Task LoadAllJobCardsAsync(IPage page)
    {
        // The results list may lazy-load cards as it scrolls: keep scrolling the last
        // card into view until the count stops growing.
        var cards = page.Locator(Selectors.JobCardContainer);
        var previous = -1;

        for (var round = 0; round < 15; round++)
        {
            var current = await cards.CountAsync();
            if (current == previous || current == 0)
                break;

            previous = current;
            // The list re-renders while it loads: a card counted a moment ago may be replaced before the scroll.
            // Then count again on the next round instead of failing the whole cycle.
            if (!await TryScrollIntoViewAsync(cards.Nth(current - 1)))
                previous = -1;
            await Pause(1200);
        }

        if (await cards.CountAsync() > 0)
            await TryScrollIntoViewAsync(cards.First);
    }

    private async Task<bool> TryScrollIntoViewAsync(ILocator card)
    {
        try
        {
            await card.ScrollIntoViewIfNeededAsync(new LocatorScrollIntoViewIfNeededOptions { Timeout = 5000 });
            return true;
        }
        catch (Exception ex) when (ex is PlaywrightException or TimeoutException)
        {
            _logger.LogDebug("Job card changed while scrolling the list ({Message}); counting again.",
                ex.Message.Split('\n')[0]);
            return false;
        }
    }

    private async Task<JobListing?> ScrapeJobDetailsAsync(IPage page, string jobUrl)
    {
        try
        {
            var details = await page.EvaluateAsync<JobPanelDetails?>(@"(sel) => {
                const panel = document.querySelector(sel.panel);
                if (!panel) return null;
                const text = el => (el?.innerText ?? '').trim();

                const titleLink = panel.querySelector(sel.title);
                const titleP = titleLink?.closest('p');

                // Location is the first '·'-separated line after the title, e.g. 'Brasil · há 2 dias · ...'
                let location = '';
                for (const p of panel.querySelectorAll('p')) {
                    if (titleP && !(titleP.compareDocumentPosition(p) & Node.DOCUMENT_POSITION_FOLLOWING)) continue;
                    const t = text(p);
                    if (t.includes('·')) { location = t.split('·')[0].trim(); break; }
                }

                return {
                    title: text(titleLink),
                    company: text(panel.querySelector(sel.company)),
                    location,
                    description: text(panel.querySelector(sel.description)),
                    alreadyApplied: (panel.innerText ?? '').includes(sel.applied)
                };
            }", new
            {
                panel = Selectors.JobDetailsPanel,
                title = Selectors.JobTitleLink,
                company = Selectors.CompanyLink,
                description = Selectors.JobDescription,
                applied = Selectors.AlreadyAppliedText
            });

            if (details is null || string.IsNullOrWhiteSpace(details.Title))
                return null;

            if (details.AlreadyApplied)
            {
                _logger.LogDebug("Skipping already applied job: {Title}", details.Title);
                return null;
            }

            var kind = await ReadApplyKindAsync(page);

            return new JobListing
            {
                Title = details.Title,
                Company = details.Company,
                Location = details.Location,
                Description = details.Description,
                JobUrl = jobUrl,
                Kind = kind
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(LogSafe.Of(ex), "Error scraping job details at {Url}", jobUrl);
            return null;
        }
    }

    private async Task<ApplyKind> ReadApplyKindAsync(IPage page)
    {
        for (var check = 1; ; check++)
        {
            var actions = await page.EvaluateAsync<ApplyActionDetails[]>(@"(sel) => {
                const panel = document.querySelector(sel.panel);
                if (!panel) return [];
                return Array.from(panel.querySelectorAll(sel.actions)).map(el => ({
                    text: (el.innerText ?? '').trim(),
                    ariaLabel: el.getAttribute('aria-label') ?? '',
                    hasApplyClass: el.matches(sel.applyClass)
                }));
            }", new { panel = Selectors.JobDetailsPanel, actions = Selectors.ApplyActions, applyClass = Selectors.ApplyButtonClass });

            var kind = ApplyButtonClassifier.Classify(actions.Select(a => new ApplyActionCandidate(a.Text, a.AriaLabel, a.HasApplyClass)));
            if (kind != ApplyKind.None || check >= APPLY_BUTTON_CHECKS)
                return kind;

            await Pause(500);
        }
    }

    private class ApplyActionDetails
    {
        [JsonPropertyName("text")] public string Text { get; set; } = string.Empty;
        [JsonPropertyName("ariaLabel")] public string AriaLabel { get; set; } = string.Empty;
        [JsonPropertyName("hasApplyClass")] public bool HasApplyClass { get; set; }
    }

    private class JobPanelDetails
    {
        [JsonPropertyName("title")] public string Title { get; set; } = string.Empty;
        [JsonPropertyName("company")] public string Company { get; set; } = string.Empty;
        [JsonPropertyName("location")] public string Location { get; set; } = string.Empty;
        [JsonPropertyName("description")] public string Description { get; set; } = string.Empty;
        [JsonPropertyName("alreadyApplied")] public bool AlreadyApplied { get; set; }
    }

    private async Task<bool> GoToNextPageAsync(IPage page, int currentPage)
    {
        try
        {
            var nextPageButton = page.Locator(string.Format(Selectors.PaginationPageButtonFormat, currentPage + 1));
            if (await nextPageButton.CountAsync() > 0)
            {
                await nextPageButton.First.ClickAsync();
                await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
                return true;
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(LogSafe.Of(ex), "No more pages available");
        }

        return false;
    }

    private string BuildSearchUrl(bool easyApplyOnly)
    {
        var baseUrl = "https://www.linkedin.com/jobs/search/";
        var queryParams = new List<string>
        {
            $"keywords={HttpUtility.UrlEncode(_settings.Keywords)}",
            $"geoId={_settings.GeoId}",
            $"distance={_settings.Distance}",
            $"f_E={_settings.ExperienceLevel}",
            $"f_WT={_settings.RemoteFilter}"
        };

        if (easyApplyOnly)
            queryParams.Add("f_AL=true");

        return $"{baseUrl}?{string.Join("&", queryParams)}";
    }

    public async Task DismissJobAsync(IPage page, string jobUrl)
    {
        try
        {
            // Only the button of the job's own card: any other one on the page would hide another job.
            var jobId = jobUrl.Split('?')[0].TrimEnd('/').Split('/').Last();
            var dismissButton = page.Locator(string.Format(Selectors.JobCardByIdFormat, jobId))
                .Locator(Selectors.JobCardDismissButton);
            if (await dismissButton.CountAsync() > 0 && await dismissButton.First.IsVisibleAsync())
            {
                await dismissButton.First.ClickAsync();
                _logger.LogInformation("Dismissed incompatible job from feed");
                await Pause(1000);
            }
            else
            {
                _logger.LogDebug("The card of the job is not on the page: not dismissed");
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(LogSafe.Of(ex), "Failed to dismiss job at {Url}", jobUrl);
        }
    }
}
