using Moq;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.AppServices;
using LinkedinBot.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;

namespace LinkedinBot.Tests.Infra.AppServices;

public class LinkedInSearchAppServiceTest
{
    private static LinkedInSearchAppService CreateSut(bool easyApply = true, int maxApplications = 10) =>
        new(Options.Create(new JobSearchSettings { Keywords = "dev", EasyApply = easyApply, MaxApplicationsPerRun = maxApplications }),
            Options.Create(new BrowserSettings()), NullLogger<LinkedInSearchAppService>.Instance)
        {
            Pause = _ => Task.CompletedTask
        };

    [BrowserFact]
    public async Task CollectJobsAsync_ShouldClassifyEachJobByItsApplyButton()
    {
        // Arrange
        await using var page = await JobSearchPage.OpenAsync(
        [
            new FakeJob("1", JobSearchPage.EASY_APPLY),
            new FakeJob("2", JobSearchPage.EXTERNAL),
            new FakeJob("3", JobSearchPage.CLASS_ONLY),
            new FakeJob("4", JobSearchPage.CLOSED),
            new FakeJob("5", JobSearchPage.DRAFT)
        ]);

        // Act
        var jobs = await CreateSut().CollectJobsAsync(page.Page);

        // Assert: the shared CSS class alone classifies nothing
        Assert.Equal([ApplyKind.EasyApply, ApplyKind.External, ApplyKind.None, ApplyKind.None, ApplyKind.EasyApply], jobs.Select(j => j.Kind));
    }

    [BrowserFact]
    public async Task CollectJobsAsync_ShouldKeepTheEasyApplyFilter()
    {
        // Arrange
        await using var page = await JobSearchPage.OpenAsync([new FakeJob("1", JobSearchPage.EASY_APPLY)]);

        // Act
        await CreateSut().CollectJobsAsync(page.Page);

        // Assert
        Assert.Contains("f_AL=true", Assert.Single(page.Searches));
    }

    private static async Task<List<JobListing>> CollectAllAsync(IPage page, int maxPages, Func<string, bool>? skip = null)
    {
        var jobs = new List<JobListing>();
        await foreach (var job in CreateSut().CollectAllKindsAsync(page, maxPages,
            url => Task.FromResult(skip?.Invoke(url) ?? false), () => false, CancellationToken.None))
            jobs.Add(job);
        return jobs;
    }

    private static FakeJob[] ExternalJobs(params string[] ids) =>
        ids.Select(id => new FakeJob(id, JobSearchPage.EXTERNAL)).ToArray();

    [BrowserFact]
    public async Task CollectAllKindsAsync_ShouldSearchWithoutTheFilter_UpToThePageLimit()
    {
        await using var page = await JobSearchPage.OpenAsync(ExternalJobs("1"), ExternalJobs("2"), ExternalJobs("3"));

        var jobs = await CollectAllAsync(page.Page, maxPages: 2);

        Assert.Equal(2, jobs.Count);
        Assert.DoesNotContain("f_AL", Assert.Single(page.Searches));
    }

    [BrowserFact]
    public async Task CollectAllKindsAsync_ShouldNotOpenASkippedJob()
    {
        await using var page = await JobSearchPage.OpenAsync([ExternalJobs("1", "2")]);

        var jobs = await CollectAllAsync(page.Page, maxPages: 3, skip: url => url.EndsWith("/1/"));

        Assert.Equal("https://www.linkedin.com/jobs/view/2/", Assert.Single(jobs).JobUrl);
        Assert.Equal(["2"], await page.ClickedAsync());
    }

    [BrowserFact]
    public async Task CollectAllKindsAsync_ShouldStopOpeningJobs_WhenTheCallerStops()
    {
        await using var page = await JobSearchPage.OpenAsync([ExternalJobs("1", "2", "3")]);

        await foreach (var _ in CreateSut().CollectAllKindsAsync(page.Page, 3, _ => Task.FromResult(false), () => false, CancellationToken.None))
            break;

        Assert.Equal(["1"], await page.ClickedAsync());
    }

    [BrowserFact]
    public async Task CollectAllKindsAsync_ShouldOpenNoOtherCardNorPage_OnceToldToStop()
    {
        await using var page = await JobSearchPage.OpenAsync(ExternalJobs("1", "2"), ExternalJobs("3"));
        var opened = 0;

        await foreach (var _ in CreateSut().CollectAllKindsAsync(page.Page, 3, _ => Task.FromResult(false),
            () => opened > 0, CancellationToken.None))
            opened++;

        Assert.Equal(["1"], await page.ClickedAsync());
        Assert.Equal(1, await page.Page.Locator("button[aria-label='Página 2']").CountAsync());
    }

    [BrowserFact]
    public async Task DismissJobAsync_ShouldDismissOnlyTheGivenJob()
    {
        await using var page = await JobSearchPage.OpenAsync([ExternalJobs("1", "55", "5")]);
        await CollectAllAsync(page.Page, maxPages: 1);

        await CreateSut().DismissJobAsync(page.Page, "https://www.linkedin.com/jobs/view/5/");
        await CreateSut().DismissJobAsync(page.Page, "https://www.linkedin.com/jobs/view/9/");

        Assert.Equal(["5"], await page.DismissedAsync());
    }

    [BrowserFact]
    public async Task CollectAllKindsAsync_ShouldSaveNoFiles_WhenNothingIsFound()
    {
        await using var page = await JobSearchPage.OpenAsync([Array.Empty<FakeJob>()]);
        string[] Files() => Directory.Exists("debug") ? Directory.GetFiles("debug") : [];
        var before = Files();

        var jobs = await CollectAllAsync(page.Page, maxPages: 3);

        Assert.Empty(jobs);
        Assert.Equal(before, Files());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CollectJobsAsync_ShouldSaveTheEmptyPage_OnlyWithDiagnosticsOn_AndLogTheAddressWithoutQuery(bool save)
    {
        // Arrange: a search page without job cards
        var page = new Mock<IPage>();
        page.SetupGet(p => p.Url).Returns("https://www.linkedin.com/jobs/search/?keywords=SECRET");
        page.Setup(p => p.WaitForSelectorAsync(It.IsAny<string>(), It.IsAny<PageWaitForSelectorOptions?>()))
            .ThrowsAsync(new TimeoutException());
        var logger = new ListLogger<LinkedInSearchAppService>();
        var sut = new LinkedInSearchAppService(Options.Create(new JobSearchSettings { Keywords = "dev" }),
            Options.Create(new BrowserSettings { SaveDiagnostics = save }), logger) { Pause = _ => Task.CompletedTask };

        // Act
        var jobs = await sut.CollectJobsAsync(page.Object);

        // Assert
        Assert.Empty(jobs);
        page.Verify(p => p.ContentAsync(), save ? Times.Once() : Times.Never());
        page.Verify(p => p.ScreenshotAsync(It.IsAny<PageScreenshotOptions?>()), save ? Times.Once() : Times.Never());
        Assert.DoesNotContain("SECRET", logger.Lines.Last());
    }
}
