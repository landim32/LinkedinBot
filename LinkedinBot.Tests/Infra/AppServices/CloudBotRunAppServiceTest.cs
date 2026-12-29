using System.Text;
using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.Domain.Saas.Services;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.Domain.Services.Interfaces;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.DTO.LinkedInSessions;
using LinkedinBot.DTO.Models;
using LinkedinBot.DTO.Resumes;
using LinkedinBot.Infra.Interfaces.AppServices;
using LinkedinBot.Infra.Saas.AppServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;
using Moq;

using LinkedinBot.Tests.Helpers;

namespace LinkedinBot.Tests.Infra.AppServices;

public class CloudBotRunAppServiceTest : IDisposable
{
    private const long USER_ID = 5;
    private const long SEARCH_ID = 7;
    private const string STORAGE_STATE = "{\"cookies\":[{\"name\":\"li_at\"}]}";
    private static readonly LinkedInSessionVersion SESSION_VERSION = new(3, new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc));

    private readonly Mock<ISearchPreferenceRepository> _searches = new();
    private readonly Mock<IResumeService> _resumes = new();
    private readonly Mock<ILinkedInSessionService> _sessions = new();
    private readonly Mock<ICurrentUserAccessor> _currentUser = new();
    private readonly Mock<IBrowserPoolAppService> _browsers = new();
    private readonly Mock<IBrowserSession> _browser = new();
    private readonly Mock<ICurrentUserContext> _runUser = new();
    private readonly Mock<ILinkedInSearchAppService> _search = new();
    private readonly Mock<ILinkedInAuthAppService> _auth = new();
    private readonly Mock<ILinkedInAccessService> _access = new();
    private readonly Mock<IPage> _page = new();
    private readonly CancellationTokenSource _contextClosed = new();
    private readonly ServiceProvider _provider;
    private readonly CloudBotRunAppService _sut;
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "linkedinbot-tests-" + Guid.NewGuid().ToString("N"));
    private CloudRunContext? _configuredRun;
    private string? _pdfSeenDuringTheRun;

    public CloudBotRunAppServiceTest()
    {
        _currentUser.SetupGet(c => c.UserId).Returns(USER_ID);
        _searches.Setup(r => r.GetByIdAsync(SEARCH_ID))
            .ReturnsAsync(new SearchPreference { SearchPreferenceId = SEARCH_ID, UserId = USER_ID, Enabled = true, Keywords = ".NET" });
        _resumes.Setup(r => r.GetAsync()).ReturnsAsync(new ResumeInfo { Markdown = "# CV" });
        _resumes.Setup(r => r.OpenFileAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new ResumeFile(new MemoryStream(Encoding.ASCII.GetBytes("%PDF-1.4 test")), "John Doe CV.pdf"));
        _sessions.Setup(s => s.GetVersionAsync()).ReturnsAsync(SESSION_VERSION);
        _sessions.Setup(s => s.GetStorageStateAsync()).ReturnsAsync(STORAGE_STATE);
        _sessions.Setup(s => s.TryRefreshStorageStateAsync(It.IsAny<LinkedInSessionVersion>(), It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        _page.SetupGet(p => p.Url).Returns("https://www.linkedin.com/feed/");
        _page.Setup(p => p.GotoAsync(It.IsAny<string>(), It.IsAny<PageGotoOptions?>())).ReturnsAsync((IResponse?)null);
        _browser.SetupGet(b => b.Page).Returns(_page.Object);
        _browser.SetupGet(b => b.UserId).Returns(USER_ID);
        _browser.SetupGet(b => b.Closed).Returns(_contextClosed.Token);
        _browser.Setup(b => b.ExportStorageStateAsync()).ReturnsAsync(STORAGE_STATE);
        _browsers.Setup(b => b.AcquireAsync(USER_ID, It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(_browser.Object);

        _search.Setup(s => s.CollectJobsAsync(_page.Object))
            .Callback(() => _pdfSeenDuringTheRun = _configuredRun?.Resume.PdfPath)
            .ReturnsAsync([]);

        // The run scope: what RegisterCloudBot gives CloudBotCycleAppService, with the LinkedIn services mocked.
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped(_ => _runUser.Object);
        services.AddScoped<CloudRunContext>();
        services.AddScoped<CloudBotCycleAppService>(sp =>
        {
            _configuredRun = sp.GetRequiredService<CloudRunContext>();
            return new CloudBotCycleAppService(_auth.Object, _search.Object, Mock.Of<ILinkedInApplyAppService>(),
                Mock.Of<IExternalApplyUrlAppService>(), Mock.Of<IJobAnalyzerService>(), new CloudJobRoutingService(), Mock.Of<IJobTrackingService>(),
                _configuredRun, NullLogger<CloudBotCycleAppService>.Instance);
        });
        _provider = services.BuildServiceProvider();

        _sut = new CloudBotRunAppService(_searches.Object, _resumes.Object, _sessions.Object, _currentUser.Object, _browsers.Object,
            _provider.GetRequiredService<IServiceScopeFactory>(), Options.Create(new CloudBrowserSettings()),
            Options.Create(new BotQueueSettings()), _access.Object,
            NullLogger<CloudBotRunAppService>.Instance)
        {
            TempRoot = _tempRoot
        };
    }

    public void Dispose()
    {
        _provider.Dispose();
        _contextClosed.Dispose();
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }

    [Fact]
    public async Task RunAsync_ShouldRunTheCycleInAnIsolatedContextWithTheUsersSession()
    {
        // Act
        var result = await _sut.RunAsync(SEARCH_ID, CancellationToken.None);

        // Assert
        Assert.Null(result.SkipReason);
        _browsers.Verify(b => b.AcquireAsync(USER_ID, STORAGE_STATE, It.IsAny<CancellationToken>()), Times.Once);
        // The run scope has the same user as the job, before any data access.
        _runUser.Verify(u => u.SetUser(USER_ID), Times.Once);
        Assert.NotNull(_configuredRun);
        Assert.Equal(".NET", _configuredRun!.JobSearch.Keywords);
        _browser.Verify(b => b.DisposeAsync(), Times.Once);
    }

    [Fact]
    public async Task RunAsync_ShouldKeepTheRefreshedSession_AfterACompletedCycle()
    {
        // Act
        await _sut.RunAsync(SEARCH_ID, CancellationToken.None);

        // Assert: the cookies are kept against the session as it was when the run started
        _sessions.Verify(s => s.TryRefreshStorageStateAsync(SESSION_VERSION, It.IsAny<Stream>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RunAsync_ShouldNeverCreateOrOverwriteTheSessionThroughTheUsersSaveMethods()
    {
        // Act
        await _sut.RunAsync(SEARCH_ID, CancellationToken.None);

        // Assert
        _sessions.Verify(s => s.SaveStorageStateAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()), Times.Never);
        _sessions.Verify(s => s.SaveCredentialsAsync(It.IsAny<LinkedInCredentialsInfo>()), Times.Never);
    }

    [Fact]
    public async Task RunAsync_ShouldTakeTheSessionVersionBeforeTheCookies()
    {
        // Arrange: if the user changes the session between the two reads, the version must be the older one
        var order = new List<string>();
        _sessions.Setup(s => s.GetVersionAsync()).Callback(() => order.Add("version")).ReturnsAsync(SESSION_VERSION);
        _sessions.Setup(s => s.GetStorageStateAsync()).Callback(() => order.Add("cookies")).ReturnsAsync(STORAGE_STATE);
        _sessions.Setup(s => s.GetCredentialsAsync()).Callback(() => order.Add("credentials")).ReturnsAsync((LinkedInCredentials?)null);

        // Act
        await _sut.RunAsync(SEARCH_ID, CancellationToken.None);

        // Assert
        Assert.Equal(["version", "cookies", "credentials"], order);
    }

    [Fact]
    public async Task RunAsync_ShouldNotChangeTheResult_WhenTheUserChangedTheSessionDuringTheRun()
    {
        // Arrange: the user disconnected or replaced the session, so the refreshed cookies are discarded
        _sessions.Setup(s => s.TryRefreshStorageStateAsync(It.IsAny<LinkedInSessionVersion>(), It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        // Act
        var result = await _sut.RunAsync(SEARCH_ID, CancellationToken.None);

        // Assert
        Assert.Null(result.SkipReason);
        _browser.Verify(b => b.DisposeAsync(), Times.Once);
    }

    [Fact]
    public async Task RunAsync_ShouldNotKeepCookies_WhenTheSessionDisappearedBeforeTheyWereRead()
    {
        // Arrange: the version read finds no session (the user disconnected right then)
        _sessions.Setup(s => s.GetVersionAsync()).ReturnsAsync((LinkedInSessionVersion?)null);

        // Act
        var result = await _sut.RunAsync(SEARCH_ID, CancellationToken.None);

        // Assert
        Assert.Null(result.SkipReason);
        _sessions.Verify(s => s.TryRefreshStorageStateAsync(It.IsAny<LinkedInSessionVersion>(), It.IsAny<Stream>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RunAsync_ShouldNotFail_WhenTheRefreshedSessionIsRejected()
    {
        // Arrange
        _sessions.Setup(s => s.TryRefreshStorageStateAsync(It.IsAny<LinkedInSessionVersion>(), It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new BadRequestException("The session has no li_at cookie."));

        // Act
        var result = await _sut.RunAsync(SEARCH_ID, CancellationToken.None);

        // Assert
        Assert.Null(result.SkipReason);
    }

    [Fact]
    public async Task RunAsync_ShouldWriteTheResumePdfForTheUpload_AndDeleteItAtTheEnd()
    {
        // Act
        await _sut.RunAsync(SEARCH_ID, CancellationToken.None);

        // Assert
        Assert.NotNull(_pdfSeenDuringTheRun);
        Assert.Equal(CloudBotRunAppService.RESUME_FILE_NAME, Path.GetFileName(_pdfSeenDuringTheRun));
        Assert.StartsWith(_tempRoot, _pdfSeenDuringTheRun);
        Assert.False(File.Exists(_pdfSeenDuringTheRun));
        Assert.Empty(Directory.Exists(_tempRoot) ? Directory.GetFileSystemEntries(_tempRoot) : []);
    }

    [Fact]
    public async Task RunAsync_ShouldGoOnWithoutTheUpload_WhenThePdfIsUnavailable()
    {
        // Arrange
        _resumes.Setup(r => r.OpenFileAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new NotFoundException("Resume not found."));

        // Act
        var result = await _sut.RunAsync(SEARCH_ID, CancellationToken.None);

        // Assert
        Assert.Null(result.SkipReason);
        Assert.Equal(string.Empty, _pdfSeenDuringTheRun);
    }

    [Fact]
    public async Task RunAsync_ShouldThrow_WhenTheJobHasNoUser()
    {
        // Arrange
        _currentUser.SetupGet(c => c.UserId).Returns(0);

        // Act
        var exception = await Record.ExceptionAsync(() => _sut.RunAsync(SEARCH_ID, CancellationToken.None));

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
        _browsers.Verify(b => b.AcquireAsync(It.IsAny<long>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RunAsync_ShouldSkip_WhenTheSearchIsNotTheUsers()
    {
        // Arrange: user-filtered repository → another user's search reads as missing
        _searches.Setup(r => r.GetByIdAsync(SEARCH_ID)).ReturnsAsync((SearchPreference?)null);

        // Act
        var result = await _sut.RunAsync(SEARCH_ID, CancellationToken.None);

        // Assert
        Assert.Equal(BotRun.REASON_SEARCH_UNAVAILABLE, result.SkipReason);
    }

    [Fact]
    public async Task RunAsync_ShouldSkip_WhenThereIsNoResume()
    {
        // Arrange
        _resumes.Setup(r => r.GetAsync()).ThrowsAsync(new NotFoundException("Resume not found."));

        // Act
        var result = await _sut.RunAsync(SEARCH_ID, CancellationToken.None);

        // Assert
        Assert.Equal(BotRun.REASON_NO_RESUME, result.SkipReason);
        _browsers.Verify(b => b.AcquireAsync(It.IsAny<long>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RunAsync_ShouldSkip_WhenThereIsNoLinkedInSession()
    {
        // Arrange
        _sessions.Setup(s => s.GetStorageStateAsync()).ReturnsAsync((string?)null);
        _sessions.Setup(s => s.GetCredentialsAsync()).ReturnsAsync((LinkedInCredentials?)null);

        // Act
        var result = await _sut.RunAsync(SEARCH_ID, CancellationToken.None);

        // Assert
        Assert.Equal(BotRun.REASON_NO_LINKEDIN_SESSION, result.SkipReason);
        _browsers.Verify(b => b.AcquireAsync(It.IsAny<long>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RunAsync_ShouldFailTheAttempt_WithoutTheDetail_WhenTheWatchdogClosesTheContext()
    {
        // Arrange: the context is closed while the cycle runs, so Playwright fails with "target closed"
        _search.Setup(s => s.CollectJobsAsync(_page.Object))
            .Callback(_contextClosed.Cancel)
            .ThrowsAsync(new PlaywrightException("Target page, context or browser has been closed"));

        // Act
        var exception = await Record.ExceptionAsync(() => _sut.RunAsync(SEARCH_ID, CancellationToken.None));

        // Assert: a failed attempt (retried by the queue), not a shutdown
        Assert.IsType<InvalidOperationException>(exception);
        _browser.Verify(b => b.DisposeAsync(), Times.Once);
        _sessions.Verify(s => s.TryRefreshStorageStateAsync(It.IsAny<LinkedInSessionVersion>(), It.IsAny<Stream>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RunAsync_ShouldBeCancelled_WhenTheRunTimesOut()
    {
        // Arrange
        using var timeout = new CancellationTokenSource();
        _search.Setup(s => s.CollectJobsAsync(_page.Object))
            .Callback(timeout.Cancel)
            .ThrowsAsync(new PlaywrightException("Target page, context or browser has been closed"));

        // Act
        var exception = await Record.ExceptionAsync(() => _sut.RunAsync(SEARCH_ID, timeout.Token));

        // Assert
        Assert.IsAssignableFrom<OperationCanceledException>(exception);
        Assert.Empty(Directory.Exists(_tempRoot) ? Directory.GetFileSystemEntries(_tempRoot) : []);
    }

    [Fact]
    public async Task RunAsync_ShouldNotQuoteTheVerificationAddress_WhenTheRunTimesOut()
    {
        // Arrange
        using var timeout = new CancellationTokenSource();
        _search.Setup(s => s.CollectJobsAsync(_page.Object))
            .Callback(timeout.Cancel)
            .ThrowsAsync(new PlaywrightException(
                "navigating to \"https://www.linkedin.com/checkpoint/challenge/CHALLENGE-ID?token=SECRET\""));

        // Act
        var exception = await Record.ExceptionAsync(() => _sut.RunAsync(SEARCH_ID, timeout.Token));

        // Assert: the queue logs the whole exception, the inner one included
        var text = Assert.IsAssignableFrom<OperationCanceledException>(exception).ToString();
        Assert.Contains(nameof(PlaywrightException), text);
        Assert.DoesNotContain("CHALLENGE-ID", text);
        Assert.DoesNotContain("SECRET", text);
    }

    [Fact]
    public async Task RunAsync_ShouldReportTheLostAccess_AndNotSaveTheSession_WhenTheLoginFails()
    {
        // Arrange
        _auth.Setup(a => a.TryLogInAsync(_page.Object, It.IsAny<CancellationToken>())).ReturnsAsync(LinkedInAccess.SessionExpired);
        _access.Setup(a => a.ReportAsync(LinkedInAccess.SessionExpired, SESSION_VERSION)).ReturnsAsync(BotRun.REASON_SESSION_EXPIRED);

        // Act
        var result = await _sut.RunAsync(SEARCH_ID, CancellationToken.None);

        // Assert
        Assert.Equal(BotRun.REASON_SESSION_EXPIRED, result.SkipReason);
        _access.Verify(a => a.ReportAsync(LinkedInAccess.Confirmed, It.IsAny<LinkedInSessionVersion?>()), Times.Never);
        _sessions.Verify(s => s.TryRefreshStorageStateAsync(It.IsAny<LinkedInSessionVersion>(), It.IsAny<Stream>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RunAsync_ShouldResetTheUnconfirmedRuns_EvenWhenTheRunFailsAfterTheLogin()
    {
        // Arrange
        _search.Setup(s => s.CollectJobsAsync(_page.Object)).ThrowsAsync(new PlaywrightException(
            "navigating to https://www.linkedin.com/checkpoint/challenge/abc?token=SECRET"));
        _page.SetupGet(p => p.Context).Returns((IBrowserContext)null!);

        // Act
        var exception = await Record.ExceptionAsync(() => _sut.RunAsync(SEARCH_ID, CancellationToken.None));

        // Assert: and the address of the verification never leaves the run.
        Assert.DoesNotContain("SECRET", exception!.ToString());
        _access.Verify(a => a.ReportAsync(LinkedInAccess.Confirmed, SESSION_VERSION), Times.Once);
    }

    [Fact]
    public async Task RunAsync_ShouldNotReportALostAccess_WhenTheRunIsCancelledDuringTheLogin()
    {
        // Arrange
        using var timeout = new CancellationTokenSource();
        _auth.Setup(a => a.TryLogInAsync(_page.Object, It.IsAny<CancellationToken>()))
            .Callback(timeout.Cancel).ReturnsAsync(LinkedInAccess.SessionExpired);

        // Act
        var exception = await Record.ExceptionAsync(() => _sut.RunAsync(SEARCH_ID, timeout.Token));

        // Assert
        Assert.IsAssignableFrom<OperationCanceledException>(exception);
        _access.Verify(a => a.ReportAsync(It.IsAny<LinkedInAccess>(), It.IsAny<LinkedInSessionVersion?>()), Times.Never);
    }

    [Theory]
    [InlineData(23, 1)]
    [InlineData(25, 0)]
    public async Task RunAsync_ShouldCountTheExternalSearchDeadline_FromBeforeTheWaitForABrowser(int minutesWaiting, int searches)
    {
        // Arrange: the default run timeout is 30 minutes, so the second search has 24
        var clock = new ManualTimeProvider();
        _sut.Clock = clock;
        _browsers.Setup(b => b.AcquireAsync(USER_ID, It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Callback(() => clock.Advance(TimeSpan.FromMinutes(minutesWaiting)))
            .ReturnsAsync(_browser.Object);

        // Act
        await _sut.RunAsync(SEARCH_ID, CancellationToken.None);

        // Assert
        _search.Verify(s => s.CollectAllKindsAsync(_page.Object, 3, It.IsAny<Func<string, Task<bool>>>(), It.IsAny<Func<bool>>(),
            It.IsAny<CancellationToken>()), Times.Exactly(searches));
    }
}
