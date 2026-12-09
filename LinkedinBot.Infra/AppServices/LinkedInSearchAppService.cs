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
    private readonly ApplicationMode _mode;
    private readonly ILogger<LinkedInSearchAppService> _logger;

    public LinkedInSearchAppService(IOptions<JobSearchSettings> settings, ILogger<LinkedInSearchAppService> logger)
    {
        _settings = settings.Value;
        _logger = logger;

        // Already validated at startup by Initializer; fall back to the safe default here.
        _mode = Enum.TryParse<ApplicationMode>(_settings.ApplicationMode, ignoreCase: true, out var mode)
            ? mode
            : ApplicationMode.EasyApplyOnly;
    }

    public async Task<List<JobListing>> CollectJobsAsync(IPage page)
    {
        var url = BuildSearchUrl();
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
        }
        catch (TimeoutException)
        {
            var screenshotPath = Path.GetFullPath(
                Path.Combine("debug", $"no-job-cards-{DateTime.Now:yyyyMMdd-HHmmss}.png"));
            Directory.CreateDirectory(Path.GetDirectoryName(screenshotPath)!);
            await page.ScreenshotAsync(new PageScreenshotOptions { Path = screenshotPath, FullPage = true });
            await File.WriteAllTextAsync(Path.ChangeExtension(screenshotPath, ".html"), await page.ContentAsync());

            _logger.LogWarning(
                "No job cards found on the search page. Current URL: {Url} | Title: {Title} | Screenshot: {Screenshot}",
                page.Url, await page.TitleAsync(), screenshotPath);
            return new List<JobListing>();
        }

        await Task.Delay(2000);

        var jobs = new List<JobListing>();
        var processedJobUrls = new HashSet<string>();
        var currentPage = 1;

        while (jobs.Count < _settings.MaxApplicationsPerRun)
        {
            _logger.LogInformation("Processing search results page {Page}...", currentPage);

            var pageJobs = await ScrapeCurrentPageAsync(page, processedJobUrls);
            jobs.AddRange(pageJobs);

            _logger.LogInformation("Collected {Count} jobs so far (page {Page})", jobs.Count, currentPage);

            if (!await GoToNextPageAsync(page, currentPage))
                break;

            currentPage++;
            await Task.Delay(Random.Shared.Next(2000, 4000));
        }

        _logger.LogInformation("Total jobs collected: {Count}", jobs.Count);
        return jobs;
    }

    private async Task<List<JobListing>> ScrapeCurrentPageAsync(IPage page, HashSet<string> processedUrls)
    {
        var jobs = new List<JobListing>();

        _logger.LogInformation("Waiting for job list to load...");
        await Task.Delay(3000);

        await LoadAllJobCardsAsync(page);

        var jobCards = page.Locator(Selectors.JobCardContainer);
        var count = await jobCards.CountAsync();
        _logger.LogInformation("Found {Count} job cards on current page", count);

        for (var i = 0; i < count; i++)
        {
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

                await card.ScrollIntoViewIfNeededAsync();
                await card.ClickAsync();

                // Wait until the detail panel shows this job
                await page.WaitForSelectorAsync(
                    $"{Selectors.JobDetailsPanel} a[href*='/jobs/view/{jobId}/']",
                    new PageWaitForSelectorOptions { Timeout = 10000, State = WaitForSelectorState.Attached });
                await Task.Delay(Random.Shared.Next(1500, 3000));

                var job = await ScrapeJobDetailsAsync(page, jobUrl);
                if (job is not null)
                {
                    jobs.Add(job);
                    _logger.LogDebug("Scraped: {Title} at {Company}", job.Title, job.Company);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to scrape job card {Index}", i);
            }
        }

        return jobs;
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
            await cards.Nth(current - 1).ScrollIntoViewIfNeededAsync();
            await Task.Delay(1200);
        }

        if (previous > 0)
            await cards.First.ScrollIntoViewIfNeededAsync();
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
                    isEasyApply: !!panel.querySelector(sel.easyApply),
                    alreadyApplied: (panel.innerText ?? '').includes(sel.applied)
                };
            }", new
            {
                panel = Selectors.JobDetailsPanel,
                title = Selectors.JobTitleLink,
                company = Selectors.CompanyLink,
                description = Selectors.JobDescription,
                easyApply = Selectors.EasyApplyButton,
                applied = Selectors.AlreadyAppliedText
            });

            if (details is null || string.IsNullOrWhiteSpace(details.Title))
                return null;

            var alreadyApplied = page.Locator(Selectors.AlreadyApplied);
            if (await alreadyApplied.CountAsync() > 0)
            {
                _logger.LogDebug("Skipping already applied job: {Title}", details.Title);
                return null;
            }

            var kind = await ClassifyApplyKindAsync(page);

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
            _logger.LogWarning(ex, "Error scraping job details at {Url}", jobUrl);
            return null;
        }
    }

    /// <summary>
    /// Distinguishes Easy Apply from external postings by the apply button's rendered text.
    /// The ".jobs-apply-button" class alone cannot do this — LinkedIn puts it on both kinds, which
    /// previously caused every external posting to be misclassified as Easy Apply.
    /// </summary>
    private async Task<ApplyKind> ClassifyApplyKindAsync(IPage page)
    {
        try
        {
            var applyButton = page.Locator(Selectors.EasyApplyButton);
            if (await applyButton.CountAsync() == 0)
            {
                _logger.LogDebug("No apply button found; classified as {Kind}", ApplyKind.None);
                return ApplyKind.None;
            }

            var buttonText = (await applyButton.First.InnerTextAsync()).Trim();

            if (buttonText.Contains(Selectors.EasyApplyButtonText, StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogDebug("Apply button text '{Text}' → {Kind}", buttonText, ApplyKind.EasyApply);
                return ApplyKind.EasyApply;
            }

            var hasExternalIcon = await applyButton.First.Locator(Selectors.ExternalApplyIcon).CountAsync() > 0;
            _logger.LogDebug("Apply button text '{Text}' (external icon: {Icon}) → {Kind}",
                buttonText, hasExternalIcon, ApplyKind.External);

            return ApplyKind.External;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not classify apply kind; treating posting as not pursuable");
            return ApplyKind.None;
        }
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
            _logger.LogDebug(ex, "No more pages available");
        }

        return false;
    }

    private string BuildSearchUrl()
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

        // The "Cadastro Simplificado" restriction only belongs in EasyApplyOnly mode; the other
        // modes need non-Easy-Apply postings to appear in the results at all.
        if (_mode == ApplicationMode.EasyApplyOnly)
            queryParams.Add("f_AL=true");
        else
            _logger.LogInformation("Easy Apply search filter omitted (mode: {Mode})", _mode);

        return $"{baseUrl}?{string.Join("&", queryParams)}";
    }

    public async Task DismissJobAsync(IPage page, string jobUrl)
    {
        try
        {
            // Navigate to the job if not already there
            if (!page.Url.Contains(jobUrl.Split('?')[0].Split('/').Last()))
            {
                await page.GotoAsync(jobUrl, new PageGotoOptions
                {
                    WaitUntil = WaitUntilState.DOMContentLoaded,
                    Timeout = 15000
                });
                await Task.Delay(1500);
            }

            var dismissButton = page.Locator(Selectors.JobDismissButton);
            if (await dismissButton.CountAsync() > 0 && await dismissButton.First.IsVisibleAsync())
            {
                await dismissButton.First.ClickAsync();
                _logger.LogInformation("Dismissed incompatible job from feed");
                await Task.Delay(1000);
            }
            else
            {
                _logger.LogDebug("Dismiss button not found for job");
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to dismiss job at {Url}", jobUrl);
        }
    }
}
