using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Services;
using LinkedinBot.Domain.Services.Interfaces;
using LinkedinBot.DTO.LinkedInSessions;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using LinkedinBot.Infra.Saas.AppServices;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Playwright;
using Moq;

namespace LinkedinBot.Tests.Infra.AppServices;

public class CloudBotCycleAppServiceTest
{
    private const string SECRET_DETAIL = "Timeout 30000ms exceeded at https://linkedin.com/in/someone?phone=11999998888";

    private readonly Mock<ILinkedInAuthAppService> _auth = new();
    private readonly Mock<ILinkedInSearchAppService> _search = new();
    private readonly Mock<ILinkedInApplyAppService> _apply = new();
    private readonly Mock<IJobAnalyzerService> _analyzer = new();
    private readonly Mock<IJobHistoryAppService> _history = new();
    private readonly Mock<IPage> _page = new();
    private readonly List<JobHistoryEntry> _saved = [];
    private readonly SearchPreference _searchPreference = new() { SearchPreferenceId = 7, UserId = 5, CompatibilityThreshold = 0.75 };
    private LinkedInCredentials? _credentials;
    private int _maxApplications = 10;

    public CloudBotCycleAppServiceTest()
    {
        _page.SetupGet(p => p.Url).Returns("https://www.linkedin.com/feed/");
        _page.Setup(p => p.GotoAsync(It.IsAny<string>(), It.IsAny<PageGotoOptions?>())).ReturnsAsync((IResponse?)null);
        _history.Setup(h => h.SaveJobResultAsync(It.IsAny<JobHistoryEntry>()))
            .Callback<JobHistoryEntry>(_saved.Add).Returns(Task.CompletedTask);
        _search.Setup(s => s.CollectJobsAsync(_page.Object)).ReturnsAsync([]);
    }

    /// <summary>The cycle as resolved in a run scope: the run context configured with the user's settings.</summary>
    private CloudBotCycleAppService CreateSut()
    {
        var run = new CloudRunContext();
        run.Configure(_searchPreference, "# CV", _credentials, null, new CloudBrowserSettings { MaxApplicationsPerRun = _maxApplications });
        return new CloudBotCycleAppService(_auth.Object, _search.Object, _apply.Object, _analyzer.Object,
            new CloudJobRoutingService(), _history.Object, run, NullLogger<CloudBotCycleAppService>.Instance)
        {
            Pause = (_, _) => TimeSpan.Zero
        };
    }

    private static JobListing Job(int id, bool easyApply = true) =>
        new() { JobUrl = $"https://www.linkedin.com/jobs/view/{id}/", Title = $"Job {id}", Company = "ACME", IsEasyApply = easyApply };

    private void Found(params JobListing[] jobs) => _search.Setup(s => s.CollectJobsAsync(_page.Object)).ReturnsAsync(jobs.ToList());

    private void Analyzed(JobListing job, bool shouldApply, string reasoning = "AI reasoning") =>
        _analyzer.Setup(a => a.EvaluateJobAsync(job, 0.75))
            .ReturnsAsync((shouldApply, new CompatibilityResult { IsCompatible = shouldApply, ConfidenceScore = 0.8, Reasoning = reasoning }));

    [Fact]
    public async Task RunAsync_ShouldSkip_WhenTheStoredSessionIsNotLoggedIn_AndThereAreNoCredentials()
    {
        // Arrange
        _page.SetupGet(p => p.Url).Returns("https://www.linkedin.com/login");

        // Act
        var result = await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert
        Assert.Equal(BotRun.REASON_LINKEDIN_LOGIN_FAILED, result.SkipReason);
        _search.Verify(s => s.CollectJobsAsync(It.IsAny<IPage>()), Times.Never);
        _auth.Verify(a => a.EnsureLoggedInAsync(It.IsAny<IPage>()), Times.Never);
    }

    [Fact]
    public async Task RunAsync_ShouldLogInWithTheLocalFlow_WhenTheUserHasCredentials()
    {
        // Arrange
        _credentials = new LinkedInCredentials("a@b.com", "pw");

        // Act
        var result = await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert
        Assert.Null(result.SkipReason);
        _auth.Verify(a => a.EnsureLoggedInAsync(_page.Object), Times.Once);
    }

    [Fact]
    public async Task RunAsync_ShouldSkip_WhenTheLoginFails()
    {
        // Arrange
        _credentials = new LinkedInCredentials("a@b.com", "pw");
        _auth.Setup(a => a.EnsureLoggedInAsync(_page.Object)).ThrowsAsync(new InvalidOperationException(SECRET_DETAIL));

        // Act
        var result = await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert
        Assert.Equal(BotRun.REASON_LINKEDIN_LOGIN_FAILED, result.SkipReason);
        _search.Verify(s => s.CollectJobsAsync(It.IsAny<IPage>()), Times.Never);
    }

    [Fact]
    public async Task RunAsync_ShouldRouteEachJob_WithTheSearchsThreshold()
    {
        // Arrange
        var incompatible = Job(1);
        var external = Job(2, easyApply: false);
        var easyApply = Job(3);
        var formFails = Job(4);
        Found(incompatible, external, easyApply, formFails);
        Analyzed(incompatible, false, "Missing Kotlin.");
        Analyzed(external, true);
        Analyzed(easyApply, true);
        Analyzed(formFails, true);
        _apply.Setup(a => a.ApplyToJobAsync(_page.Object, easyApply, null)).ReturnsAsync(true);
        _apply.Setup(a => a.ApplyToJobAsync(_page.Object, formFails, null)).ReturnsAsync(false);

        // Act
        var result = await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert
        Assert.Null(result.SkipReason);
        Assert.Collection(_saved,
            e => { Assert.Equal("Incompatible", e.Status); Assert.Equal("Missing Kotlin.", e.Reason); },
            e => { Assert.Equal("Skipped", e.Status); Assert.Equal(UserJob.REASON_NOT_EASY_APPLY, e.Reason); },
            e => { Assert.Equal("Applied", e.Status); Assert.Null(e.Reason); Assert.NotNull(e.AppliedAt); },
            e => { Assert.Equal("Failed", e.Status); Assert.Equal(UserJob.REASON_APPLY_FAILED, e.Reason); });
        _search.Verify(s => s.DismissJobAsync(_page.Object, incompatible.JobUrl), Times.Once);
        _apply.Verify(a => a.ApplyToJobAsync(_page.Object, external, It.IsAny<Func<int, bool>?>()), Times.Never);
        // Unrecognized forms are skipped in the cloud: no interactive callback.
        _apply.Verify(a => a.ApplyToJobAsync(_page.Object, easyApply, null), Times.Once);
        _analyzer.Verify(a => a.EvaluateJobAsync(It.IsAny<JobListing>()), Times.Never);
    }

    [Fact]
    public async Task RunAsync_ShouldSkipJobsAlreadyAnalyzed()
    {
        // Arrange
        var known = Job(1);
        var fresh = Job(2, easyApply: false);
        Found(known, fresh);
        _history.Setup(h => h.IsJobAnalyzed(known.JobUrl)).Returns(true);
        Analyzed(fresh, true);

        // Act
        await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert
        _analyzer.Verify(a => a.EvaluateJobAsync(known, It.IsAny<double>()), Times.Never);
        Assert.Single(_saved);
    }

    [Fact]
    public async Task RunAsync_ShouldStopAtMaxApplicationsPerRun()
    {
        // Arrange
        _maxApplications = 1;
        var first = Job(1);
        var second = Job(2);
        Found(first, second);
        Analyzed(first, true);
        Analyzed(second, true);
        _apply.Setup(a => a.ApplyToJobAsync(_page.Object, It.IsAny<JobListing>(), null)).ReturnsAsync(true);

        // Act
        await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert: the second is left for the next run
        _analyzer.Verify(a => a.EvaluateJobAsync(second, It.IsAny<double>()), Times.Never);
        Assert.Single(_saved);
    }

    [Fact]
    public async Task RunAsync_ShouldRecordAFixedReason_AndGoOn_WhenOneJobFails()
    {
        // Arrange
        var broken = Job(1);
        var next = Job(2, easyApply: false);
        Found(broken, next);
        _analyzer.Setup(a => a.EvaluateJobAsync(broken, 0.75)).ThrowsAsync(new PlaywrightException(SECRET_DETAIL));
        Analyzed(next, true);

        // Act
        await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert: never ex.Message in the stored reason (shown by the API)
        Assert.Equal(2, _saved.Count);
        Assert.Equal("Failed", _saved[0].Status);
        Assert.Equal(UserJob.REASON_ERROR, _saved[0].Reason);
        Assert.DoesNotContain(_saved, e => (e.Reason ?? "").Contains("11999998888"));
    }

    [Fact]
    public async Task RunAsync_ShouldStop_WithoutFailingTheRemainingJobs_WhenTheContextIsClosed()
    {
        // Arrange: the watchdog closes the context while the first job is being analyzed
        using var closed = new CancellationTokenSource();
        var first = Job(1);
        var second = Job(2);
        Found(first, second);
        _analyzer.Setup(a => a.EvaluateJobAsync(first, 0.75))
            .Callback(closed.Cancel)
            .ThrowsAsync(new PlaywrightException("Target page, context or browser has been closed"));

        // Act
        var exception = await Record.ExceptionAsync(() => CreateSut().RunAsync(_page.Object, _searchPreference, closed.Token));

        // Assert
        Assert.IsType<PlaywrightException>(exception);
        Assert.Empty(_saved);
        _analyzer.Verify(a => a.EvaluateJobAsync(second, It.IsAny<double>()), Times.Never);
    }

    [Fact]
    public async Task RunAsync_ShouldNotRecordTheJob_WhenTheContextClosesDuringTheForm()
    {
        // Arrange
        using var closed = new CancellationTokenSource();
        var job = Job(1);
        Found(job);
        Analyzed(job, true);
        _apply.Setup(a => a.ApplyToJobAsync(_page.Object, job, null)).Callback(closed.Cancel).ReturnsAsync(false);

        // Act
        var exception = await Record.ExceptionAsync(() => CreateSut().RunAsync(_page.Object, _searchPreference, closed.Token));

        // Assert: picked up again by the next run
        Assert.IsAssignableFrom<OperationCanceledException>(exception);
        Assert.Empty(_saved);
    }

    [Theory]
    [InlineData("https://www.linkedin.com/feed/", true)]
    [InlineData("https://linkedin.com/feed", true)]
    [InlineData("https://www.linkedin.com/login", false)]
    [InlineData("https://evil.example/feed/?linkedin.com", false)]
    [InlineData("not a url", false)]
    public void IsFeed_ShouldOnlyAcceptTheLinkedInFeed(string url, bool expected) =>
        Assert.Equal(expected, CloudBotCycleAppService.IsFeed(url));
}
