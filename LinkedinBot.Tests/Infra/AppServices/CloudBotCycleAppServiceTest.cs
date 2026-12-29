using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Services;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.Domain.Services.Interfaces;
using LinkedinBot.DTO.LinkedInSessions;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using LinkedinBot.Infra.Saas.AppServices;
using LinkedinBot.Tests.Helpers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Playwright;
using Moq;

namespace LinkedinBot.Tests.Infra.AppServices;

public class CloudBotCycleAppServiceTest
{
    private const string SECRET_DETAIL = "Timeout 30000ms exceeded at https://linkedin.com/in/someone?phone=11999998888";

    private static readonly EasyApplyResult SENT = new(EasyApplyOutcome.Applied);
    private static readonly EasyApplyResult FORM_FAILED = new(EasyApplyOutcome.UnrecognizedStep) { Step = 2, DiscardConfirmed = true };

    private readonly Mock<ILinkedInAuthAppService> _auth = new();
    private readonly Mock<ILinkedInSearchAppService> _search = new();
    private readonly Mock<ILinkedInApplyAppService> _apply = new();
    private readonly Mock<IExternalApplyUrlAppService> _applyUrls = new();
    private readonly Mock<IJobAnalyzerService> _analyzer = new();
    private readonly InMemoryUserJobRepository _jobs = new();
    private readonly Mock<IPage> _page = new();
    private readonly Mock<IBrowserContext> _context = new();
    private readonly SearchPreference _searchPreference = new() { SearchPreferenceId = 7, UserId = 5, CompatibilityThreshold = 0.75 };
    private int _maxApplications = 10;

    public CloudBotCycleAppServiceTest()
    {
        _page.SetupGet(p => p.Url).Returns("https://www.linkedin.com/feed/");
        _page.Setup(p => p.GotoAsync(It.IsAny<string>(), It.IsAny<PageGotoOptions?>())).ReturnsAsync((IResponse?)null);
        _search.Setup(s => s.CollectJobsAsync(_page.Object)).ReturnsAsync([]);
        _context.Setup(c => c.CookiesAsync(It.IsAny<IEnumerable<string>?>()))
            .ReturnsAsync([new BrowserContextCookiesResult { Name = "li_at", Value = "x" }]);
        _page.SetupGet(p => p.Context).Returns(_context.Object);
        _auth.Setup(a => a.TryLogInAsync(_page.Object, It.IsAny<CancellationToken>())).ReturnsAsync(LinkedInAccess.Confirmed);
    }

    /// <summary>LinkedIn ends the session: the page is now the login.</summary>
    private void LogOut() => _page.SetupGet(p => p.Url).Returns("https://www.linkedin.com/login");

    /// <summary>The cycle as resolved in a run scope: the run context configured with the user's settings.</summary>
    private CloudBotCycleAppService CreateSut(IJobTrackingService? tracking = null, ILogger<CloudBotCycleAppService>? logger = null,
        CloudRunContext? run = null)
    {
        if (run is null)
        {
            run = new CloudRunContext();
            run.Configure(_searchPreference, "# CV", null, null, new CloudBrowserSettings { MaxApplicationsPerRun = _maxApplications });
        }
        return new CloudBotCycleAppService(_auth.Object, _search.Object, _apply.Object, _applyUrls.Object,
            _analyzer.Object,
            new CloudJobRoutingService(), tracking ?? new JobTrackingService(_jobs, NullLogger<JobTrackingService>.Instance),
            run, logger ?? NullLogger<CloudBotCycleAppService>.Instance)
        {
            Pause = (_, _) => TimeSpan.Zero,
            RetryDelay = _ => TimeSpan.Zero
        };
    }

    private static JobListing Job(int id, bool easyApply = true) =>
        new() { JobUrl = $"https://www.linkedin.com/jobs/view/{id}/", Title = $"Job {id}", Company = "ACME", Kind = easyApply ? ApplyKind.EasyApply : ApplyKind.External };

    private void Found(params JobListing[] jobs) => _search.Setup(s => s.CollectJobsAsync(_page.Object)).ReturnsAsync(jobs.ToList());

    private void Analyzed(JobListing job, bool shouldApply, string reasoning = "AI reasoning") =>
        _analyzer.Setup(a => a.EvaluateJobAsync(job, 0.75))
            .ReturnsAsync((shouldApply, new CompatibilityResult { IsCompatible = shouldApply, ConfidenceScore = 0.8, Reasoning = reasoning }));

    private UserJob Stored(JobListing listing) => _jobs.Jobs.Single(j => j.JobUrl == listing.JobUrl);

    [Theory]
    [InlineData(LinkedInAccess.SessionExpired)]
    [InlineData(LinkedInAccess.VerificationRequired)]
    [InlineData(LinkedInAccess.LoginRefused)]
    [InlineData(LinkedInAccess.Unconfirmed)]
    public async Task RunAsync_ShouldReportTheLostAccess_AndNotSearch_WhenTheLoginDoesNotReachTheFeed(LinkedInAccess access)
    {
        // Arrange
        _auth.Setup(a => a.TryLogInAsync(_page.Object, It.IsAny<CancellationToken>())).ReturnsAsync(access);

        // Act
        var result = await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert
        Assert.Equal(access, result.LostAccess);
        _search.Verify(s => s.CollectJobsAsync(It.IsAny<IPage>()), Times.Never);
    }

    [Fact]
    public async Task RunAsync_ShouldLogInOncePerRun_WithoutTheLocalBotsLogin()
    {
        // Act
        var result = await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert
        Assert.Null(result.LostAccess);
        _auth.Verify(a => a.TryLogInAsync(_page.Object, It.IsAny<CancellationToken>()), Times.Once);
        _auth.Verify(a => a.EnsureLoggedInAsync(It.IsAny<IPage>()), Times.Never);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunAsync_ShouldStopBeforeTrackingTheJobs_WhenLoggedOutDuringTheSearch(bool searchFails)
    {
        // Arrange
        var setup = _search.Setup(s => s.CollectJobsAsync(_page.Object)).Callback(LogOut);
        if (searchFails)
            setup.ThrowsAsync(new PlaywrightException(SECRET_DETAIL));
        else
            setup.ReturnsAsync([Job(1)]);

        // Act
        var result = await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert
        Assert.Equal(LinkedInAccess.SessionExpired, result.LostAccess);
        Assert.Empty(_jobs.Jobs);
    }

    [Fact]
    public async Task RunAsync_ShouldReportAnExpiredSession_WhenTheLoginCookieIsGone()
    {
        // Arrange
        _context.Setup(c => c.CookiesAsync(It.IsAny<IEnumerable<string>?>())).ReturnsAsync([]);

        // Act
        var result = await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert
        Assert.Equal(LinkedInAccess.SessionExpired, result.LostAccess);
    }

    [Fact]
    public async Task RunAsync_ShouldNotCountAnAttempt_WhenLoggedOutBeforeAnUnknownKindIsRecorded()
    {
        // Arrange
        var job = UnknownJob(1);
        Found(job);
        _analyzer.Setup(a => a.EvaluateJobAsync(job, 0.75)).Callback(LogOut)
            .ReturnsAsync((true, new CompatibilityResult { IsCompatible = true, ConfidenceScore = 0.8 }));

        // Act
        var result = await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert
        Assert.NotNull(result.LostAccess);
        Assert.Equal(JobStatus.Analyzed, Stored(job).Status);
        Assert.Equal(0, Stored(job).ProcessingAttempts);
    }

    [Fact]
    public async Task RunAsync_ShouldNotApply_WhenOpeningTheJobEndsAtTheLogin()
    {
        // Arrange
        var job = Job(1);
        Found(job);
        Analyzed(job, true);
        _page.Setup(p => p.GotoAsync(job.JobUrl, It.IsAny<PageGotoOptions?>())).Callback(LogOut).ReturnsAsync((IResponse?)null);

        // Act
        var result = await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert
        Assert.NotNull(result.LostAccess);
        Assert.Equal(JobStatus.AutoApply, Stored(job).Status);
        _apply.Verify(a => a.TryApplyAsync(It.IsAny<IPage>(), It.IsAny<JobListing>()), Times.Never);
    }

    [Theory]
    [InlineData(EasyApplyOutcome.Applied, JobStatus.Applied)]
    [InlineData(EasyApplyOutcome.SubmissionUnconfirmed, JobStatus.ManualPending)]
    [InlineData(EasyApplyOutcome.UnrecognizedStep, JobStatus.AutoApply)]
    public async Task RunAsync_ShouldKeepASentApplication_ButRecordNothingElse_WhenLoggedOutWhileApplying(
        EasyApplyOutcome outcome, JobStatus expected)
    {
        // Arrange
        var job = Job(1);
        var next = Job(2);
        Found(job, next);
        Analyzed(job, true);
        _apply.Setup(a => a.TryApplyAsync(_page.Object, job)).Callback(LogOut).ReturnsAsync(new EasyApplyResult(outcome) { Step = 2 });

        // Act
        var result = await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert
        Assert.NotNull(result.LostAccess);
        Assert.Equal(expected, Stored(job).Status);
        Assert.Equal(0, Stored(job).ProcessingAttempts);
        Assert.Equal(JobStatus.Found, Stored(next).Status);
    }

    [Fact]
    public async Task RunAsync_ShouldNotCountAnAttempt_WhenTheJobFailsBecauseOfTheLogout()
    {
        // Arrange
        var job = Job(1);
        Found(job);
        Analyzed(job, true);
        _page.Setup(p => p.GotoAsync(job.JobUrl, It.IsAny<PageGotoOptions?>())).Callback(LogOut)
            .ThrowsAsync(new PlaywrightException(SECRET_DETAIL));

        // Act
        var result = await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert
        Assert.NotNull(result.LostAccess);
        Assert.Equal(0, Stored(job).ProcessingAttempts);
    }

    [Fact]
    public async Task RunAsync_ShouldNotRouteAnExternalJob_WhenLoggedOutReadingItsAddress()
    {
        // Arrange
        var job = Job(1, easyApply: false);
        Found(job);
        Analyzed(job, true);
        _applyUrls.Setup(a => a.GetApplyUrlAsync(_page.Object, job, It.IsAny<CancellationToken>()))
            .Callback(LogOut).ReturnsAsync((string?)null);

        // Act
        var result = await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert
        Assert.NotNull(result.LostAccess);
        Assert.Equal(JobStatus.Analyzed, Stored(job).Status);
    }

    [Fact]
    public async Task RunAsync_ShouldReportTheLostAccess_WhenLoggedOutDismissingTheLastJob_WithoutTimeForTheSecondSearch()
    {
        // Arrange
        var clock = new ManualTimeProvider();
        var run = new CloudRunContext();
        run.Configure(_searchPreference, "# CV", null, null, new CloudBrowserSettings(), clock.GetUtcNow().AddMinutes(-1), clock);
        var job = Job(1);
        Found(job);
        Analyzed(job, false);
        _search.Setup(s => s.DismissJobAsync(_page.Object, job.JobUrl)).Callback(LogOut).Returns(Task.CompletedTask);

        // Act
        var result = await CreateSut(run: run).RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert: a completed run would save the cookies of the ended session
        Assert.Equal(LinkedInAccess.SessionExpired, result.LostAccess);
        Assert.Equal(JobStatus.Incompatible, Stored(job).Status);
        _search.Verify(s => s.CollectAllKindsAsync(It.IsAny<IPage>(), It.IsAny<int>(), It.IsAny<Func<string, Task<bool>>>(),
            It.IsAny<Func<bool>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RunAsync_ShouldNotAnalyzeTheNextJob_WhenLoggedOutDismissingAJob()
    {
        // Arrange
        var dismissed = Job(1);
        var next = Job(2);
        Found(dismissed, next);
        Analyzed(dismissed, false);
        Analyzed(next, false);
        _search.Setup(s => s.DismissJobAsync(_page.Object, dismissed.JobUrl)).Callback(LogOut).Returns(Task.CompletedTask);

        // Act
        var result = await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert
        Assert.Equal(LinkedInAccess.SessionExpired, result.LostAccess);
        Assert.Equal(JobStatus.Found, Stored(next).Status);
        _analyzer.Verify(a => a.EvaluateJobAsync(next, It.IsAny<double>()), Times.Never);
    }

    [Fact]
    public async Task RunAsync_ShouldStopTheRun_WhenLoggedOutInTheSecondSearch()
    {
        // Arrange
        Found();
        _search.Setup(s => s.CollectAllKindsAsync(_page.Object, It.IsAny<int>(), It.IsAny<Func<string, Task<bool>>>(), It.IsAny<Func<bool>>(),
                It.IsAny<CancellationToken>()))
            .Callback(LogOut)
            .Throws(new PlaywrightException(SECRET_DETAIL));

        // Act
        var result = await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert
        Assert.Equal(LinkedInAccess.SessionExpired, result.LostAccess);
    }

    [Fact]
    public async Task RunAsync_ShouldMoveEachJobThroughTheStatusFlow_WithTheSearchsThreshold()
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
        _apply.Setup(a => a.TryApplyAsync(_page.Object, easyApply)).ReturnsAsync(SENT);
        _apply.Setup(a => a.TryApplyAsync(_page.Object, formFails)).ReturnsAsync(FORM_FAILED);

        // Act
        var result = await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert
        Assert.Null(result.SkipReason);
        Assert.Equal([JobStatus.Found, JobStatus.Analyzed, JobStatus.Incompatible], _jobs.StatusesOf(incompatible.JobUrl));
        Assert.Equal("Missing Kotlin.", Stored(incompatible).Reason);
        Assert.Equal([JobStatus.Found, JobStatus.Analyzed, JobStatus.ManualPending], _jobs.StatusesOf(external.JobUrl));
        Assert.Equal(UserJob.REASON_NOT_EASY_APPLY, Stored(external).Reason);
        Assert.Equal([JobStatus.Found, JobStatus.Analyzed, JobStatus.AutoApply, JobStatus.Applied], _jobs.StatusesOf(easyApply.JobUrl));
        Assert.NotNull(Stored(easyApply).AppliedAt);
        // A form the bot cannot complete goes to the user.
        Assert.Equal([JobStatus.Found, JobStatus.Analyzed, JobStatus.AutoApply, JobStatus.ManualPending], _jobs.StatusesOf(formFails.JobUrl));
        Assert.Equal(string.Format(UserJob.REASON_UNRECOGNIZED_STEP, 2), Stored(formFails).Reason);
        Assert.Equal(PendingReasonCode.UnrecognizedStep, Stored(formFails).PendingReasonCode);
        Assert.Equal(PendingReasonCode.ExternalApplication, Stored(external).PendingReasonCode);
        Assert.All(_jobs.Jobs, j => Assert.Equal(_searchPreference.SearchPreferenceId, j.SearchPreferenceId));
        Assert.All(_jobs.Transitions.Where(t => t.ToStatus != JobStatus.Found), t => Assert.Equal(0.8, t.Score));
        _search.Verify(s => s.DismissJobAsync(_page.Object, incompatible.JobUrl), Times.Once);
        _apply.Verify(a => a.TryApplyAsync(_page.Object, external), Times.Never);
        // Unrecognized forms are skipped in the cloud: no interactive callback.
        _apply.Verify(a => a.TryApplyAsync(_page.Object, easyApply), Times.Once);
        _analyzer.Verify(a => a.EvaluateJobAsync(It.IsAny<JobListing>()), Times.Never);
    }

    private static JobListing UnknownJob(int id)
    {
        var job = Job(id);
        job.Kind = ApplyKind.None;
        return job;
    }

    [Fact]
    public async Task RunAsync_ShouldRouteTheThreeKinds_InTheSameRun()
    {
        // Arrange
        var easy = Job(1);
        var external = Job(2, easyApply: false);
        var unknown = UnknownJob(3);
        Found(easy, external, unknown);
        Analyzed(easy, true);
        Analyzed(external, true);
        Analyzed(unknown, true);
        _apply.Setup(a => a.TryApplyAsync(_page.Object, easy)).ReturnsAsync(SENT);

        // Act
        await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert
        Assert.Equal(JobStatus.Applied, Stored(easy).Status);
        Assert.Equal(JobStatus.ManualPending, Stored(external).Status);
        Assert.Equal(PendingReasonCode.ExternalApplication, Stored(external).PendingReasonCode);
        Assert.Equal(JobStatus.Analyzed, Stored(unknown).Status);
        Assert.Equal(1, Stored(unknown).ProcessingAttempts);
    }

    [Theory]
    [InlineData(ApplyKind.External, JobStatus.ManualPending)]
    [InlineData(ApplyKind.None, JobStatus.AutoApply)]
    public async Task RunAsync_ShouldNotApply_ToAnAutoApplyJobThatIsNoLongerEasyApply(ApplyKind kind, JobStatus expected)
    {
        // Arrange: an earlier run left it in AutoApply
        var job = Job(1);
        job.Kind = kind;
        Found(job);
        _jobs.Jobs.Add(new UserJob { UserJobId = 100, UserId = 5, JobUrl = job.JobUrl, Status = JobStatus.AutoApply, ShouldApply = true });

        // Act
        await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert
        Assert.Equal(expected, Stored(job).Status);
        _apply.Verify(a => a.TryApplyAsync(It.IsAny<IPage>(), It.IsAny<JobListing>()), Times.Never);
    }

    [Fact]
    public async Task RunAsync_ShouldAskTheUser_AfterThreeRunsWithoutKnowingHowToApply()
    {
        // Arrange
        var job = UnknownJob(1);
        Found(job);
        Analyzed(job, true);

        // Act
        for (var run = 0; run < UserJob.MAX_PROCESSING_ATTEMPTS; run++)
            await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert: one AI analysis only, never treated as external
        Assert.Equal(JobStatus.ManualPending, Stored(job).Status);
        Assert.Equal(PendingReasonCode.UnknownApplyKind, Stored(job).PendingReasonCode);
        Assert.Equal([JobStatus.Found, JobStatus.Analyzed, JobStatus.ManualPending], _jobs.StatusesOf(job.JobUrl));
        _analyzer.Verify(a => a.EvaluateJobAsync(job, 0.75), Times.Once);
        _apply.Verify(a => a.TryApplyAsync(It.IsAny<IPage>(), It.IsAny<JobListing>()), Times.Never);
    }

    [Fact]
    public async Task RunAsync_ShouldSkipFinishedJobs_AndContinueJobsLeftHalfWay()
    {
        // Arrange: an earlier run applied to one job and stopped another one after the analysis
        var done = Job(1);
        var waiting = Job(2, easyApply: false);
        var halfWay = Job(3);
        Found(done, waiting, halfWay);
        _jobs.Jobs.Add(new UserJob { UserJobId = 100, UserId = 5, JobUrl = done.JobUrl, Status = JobStatus.Applied });
        _jobs.Jobs.Add(new UserJob { UserJobId = 101, UserId = 5, JobUrl = waiting.JobUrl, Status = JobStatus.ManualPending });
        _jobs.Jobs.Add(new UserJob { UserJobId = 102, UserId = 5, JobUrl = halfWay.JobUrl, Status = JobStatus.Analyzed, ShouldApply = true });
        _apply.Setup(a => a.TryApplyAsync(_page.Object, halfWay)).ReturnsAsync(SENT);

        // Act
        await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert: no new AI call; the stored verdict routes it
        _analyzer.Verify(a => a.EvaluateJobAsync(It.IsAny<JobListing>(), It.IsAny<double>()), Times.Never);
        _apply.Verify(a => a.TryApplyAsync(_page.Object, done), Times.Never);
        Assert.Equal(JobStatus.Applied, Stored(halfWay).Status);
        Assert.Equal(JobStatus.ManualPending, Stored(waiting).Status);
        Assert.Equal([JobStatus.AutoApply, JobStatus.Applied], _jobs.StatusesOf(halfWay.JobUrl));
    }

    [Fact]
    public async Task RunAsync_ShouldStopAtMaxApplicationsPerRun_LeavingTheRestFound()
    {
        // Arrange
        _maxApplications = 1;
        var first = Job(1);
        var second = Job(2);
        Found(first, second);
        Analyzed(first, true);
        Analyzed(second, true);
        _apply.Setup(a => a.TryApplyAsync(_page.Object, It.IsAny<JobListing>())).ReturnsAsync(SENT);

        // Act
        await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert: the second is left for the next run
        _analyzer.Verify(a => a.EvaluateJobAsync(second, It.IsAny<double>()), Times.Never);
        Assert.Equal(JobStatus.Applied, Stored(first).Status);
        Assert.Equal(JobStatus.Found, Stored(second).Status);
    }

    [Fact]
    public async Task RunAsync_ShouldKeepTheJobForTheNextRun_AndGoOn_WhenOneJobFails()
    {
        // Arrange
        var broken = Job(1);
        var next = Job(2, easyApply: false);
        Found(broken, next);
        _analyzer.Setup(a => a.EvaluateJobAsync(broken, 0.75)).ThrowsAsync(new PlaywrightException(SECRET_DETAIL));
        Analyzed(next, true);

        // Act
        await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert: a single failure is not final (it may be transient)
        Assert.Equal(JobStatus.Found, Stored(broken).Status);
        Assert.Equal(1, Stored(broken).ProcessingAttempts);
        Assert.Equal(JobStatus.ManualPending, Stored(next).Status);
    }

    [Fact]
    public async Task RunAsync_ShouldFailTheJobWithAFixedReason_OnTheLastAttempt()
    {
        // Arrange
        var broken = Job(1);
        Found(broken);
        _jobs.Jobs.Add(new UserJob
        {
            UserJobId = 100, UserId = 5, JobUrl = broken.JobUrl, Status = JobStatus.Found,
            ProcessingAttempts = UserJob.MAX_PROCESSING_ATTEMPTS - 1
        });
        _analyzer.Setup(a => a.EvaluateJobAsync(broken, 0.75)).ThrowsAsync(new PlaywrightException(SECRET_DETAIL));

        // Act
        await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert: never ex.Message in the stored reason (shown by the API)
        Assert.Equal(JobStatus.Failed, Stored(broken).Status);
        Assert.Equal(UserJob.REASON_ERROR, Stored(broken).Reason);
        Assert.DoesNotContain(_jobs.Transitions, t => (t.Reason ?? "").Contains("11999998888"));
    }

    [Fact]
    public async Task RunAsync_ShouldGoOn_WhenRecordingTheErrorAlsoFails()
    {
        // Arrange: the database fails after the jobs were tracked
        var broken = Job(1);
        var next = Job(2);
        Found(broken, next);
        _analyzer.Setup(a => a.EvaluateJobAsync(broken, 0.75))
            .Callback(() => _jobs.FailWith = new InvalidOperationException("db down"))
            .ThrowsAsync(new PlaywrightException(SECRET_DETAIL));
        _analyzer.Setup(a => a.EvaluateJobAsync(next, 0.75))
            .Callback(() => _jobs.FailWith = null)
            .ReturnsAsync((false, new CompatibilityResult { ConfidenceScore = 0.1, Reasoning = "No." }));

        // Act
        var exception = await Record.ExceptionAsync(() => CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None));

        // Assert
        Assert.Null(exception);
        Assert.Equal(JobStatus.Incompatible, Stored(next).Status);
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
        Assert.All(_jobs.Jobs, j => Assert.Equal(JobStatus.Found, j.Status));
        Assert.All(_jobs.Jobs, j => Assert.Equal(0, j.ProcessingAttempts));
        _analyzer.Verify(a => a.EvaluateJobAsync(second, It.IsAny<double>()), Times.Never);
    }

    [Fact]
    public async Task RunAsync_ShouldLeaveTheJobInAutoApply_WhenTheContextClosesDuringTheForm()
    {
        // Arrange
        using var closed = new CancellationTokenSource();
        var job = Job(1);
        Found(job);
        Analyzed(job, true);
        _apply.Setup(a => a.TryApplyAsync(_page.Object, job)).Callback(closed.Cancel).ReturnsAsync(FORM_FAILED);

        // Act
        var exception = await Record.ExceptionAsync(() => CreateSut().RunAsync(_page.Object, _searchPreference, closed.Token));

        // Assert: picked up again by the next run
        Assert.IsAssignableFrom<OperationCanceledException>(exception);
        Assert.Equal(JobStatus.AutoApply, Stored(job).Status);
    }

    [Fact]
    public async Task RunAsync_ShouldRecordTheApplication_WhenTheRunIsCancelledRightAfterASuccessfulApply()
    {
        // Arrange
        using var closed = new CancellationTokenSource();
        var job = Job(1);
        Found(job);
        Analyzed(job, true);
        _apply.Setup(a => a.TryApplyAsync(_page.Object, job)).Callback(closed.Cancel).ReturnsAsync(SENT);

        // Act
        var exception = await Record.ExceptionAsync(() => CreateSut().RunAsync(_page.Object, _searchPreference, closed.Token));

        // Assert: saved before the cancellation is honored, so no later run applies again
        Assert.IsAssignableFrom<OperationCanceledException>(exception);
        Assert.Equal(JobStatus.Applied, Stored(job).Status);
        Assert.NotNull(Stored(job).AppliedAt);
        Assert.Equal(JobStatus.Applied, _jobs.StatusesOf(job.JobUrl)[^1]);
    }

    [Fact]
    public async Task RunAsync_ShouldRetryRecordingTheApplication_WhenTheDatabaseFailsOnce()
    {
        // Arrange
        var job = Job(1);
        Found(job);
        Analyzed(job, true);
        _apply.Setup(a => a.TryApplyAsync(_page.Object, job)).Callback(() => _jobs.FailTimes = 1).ReturnsAsync(SENT);

        // Act
        await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert
        Assert.Equal(JobStatus.Applied, Stored(job).Status);
        Assert.Equal(0, Stored(job).ProcessingAttempts);
    }

    [Fact]
    public async Task RunAsync_ShouldLogAndGoOn_WhenRecordingTheApplicationFailsEveryTime()
    {
        // Arrange
        var broken = Job(1);
        var next = Job(2);
        Found(broken, next);
        Analyzed(broken, true);
        Analyzed(next, false);
        var updatesBeforeRecording = 0;
        var updatesAfterRecording = 0;
        _apply.Setup(a => a.TryApplyAsync(_page.Object, broken))
            .Callback(() =>
            {
                updatesBeforeRecording = _jobs.UpdateCalls;
                _jobs.FailTimes = CloudBotCycleAppService.APPLICATION_RECORD_ATTEMPTS;
            })
            .ReturnsAsync(SENT);
        _analyzer.Setup(a => a.EvaluateJobAsync(next, 0.75))
            .Callback(() => updatesAfterRecording = _jobs.UpdateCalls)
            .ReturnsAsync((false, new CompatibilityResult { ConfidenceScore = 0.1, Reasoning = "No." }));

        // Act
        var exception = await Record.ExceptionAsync(() => CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None));

        // Assert: no attempt counted, and the run goes on
        Assert.Null(exception);
        Assert.Equal(CloudBotCycleAppService.APPLICATION_RECORD_ATTEMPTS, updatesAfterRecording - updatesBeforeRecording);
        Assert.Equal(JobStatus.AutoApply, Stored(broken).Status);
        Assert.Equal(0, Stored(broken).ProcessingAttempts);
        Assert.Equal(JobStatus.Incompatible, Stored(next).Status);
    }

    [Fact]
    public async Task RunAsync_ShouldLogAnError_AndKeepTheAttempts_WhenAStatusChangeIsInvalid()
    {
        // Arrange
        var bugged = Job(1);
        var next = Job(2);
        Found(bugged, next);
        Analyzed(bugged, true);
        Analyzed(next, false);
        var logger = new Mock<ILogger<CloudBotCycleAppService>>();

        // Act
        var exception = await Record.ExceptionAsync(() => CreateSut(BuggedFor(bugged), logger.Object)
            .RunAsync(_page.Object, _searchPreference, CancellationToken.None));

        // Assert
        Assert.Null(exception);
        Assert.Equal(JobStatus.Found, Stored(bugged).Status);
        Assert.Equal(0, Stored(bugged).ProcessingAttempts);
        Assert.Equal(JobStatus.Incompatible, Stored(next).Status);
        logger.Verify(l => l.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(),
            It.IsAny<InvalidJobTransitionException>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }

    [Fact]
    public async Task RunAsync_ShouldNeverFailTheJob_WhenTheStatusChangeIsInvalidOnThreeRuns()
    {
        // Arrange
        var bugged = Job(1);
        Found(bugged);
        Analyzed(bugged, true);
        var tracking = BuggedFor(bugged);

        // Act
        for (var run = 0; run < UserJob.MAX_PROCESSING_ATTEMPTS; run++)
            await CreateSut(tracking).RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert
        Assert.Equal(JobStatus.Found, Stored(bugged).Status);
        Assert.Equal(0, Stored(bugged).ProcessingAttempts);
    }

    [Fact]
    public async Task RunAsync_ShouldRecordAnUnconfirmedSubmission_EvenWhenCancelledAndTheDatabaseFailsOnce()
    {
        // Arrange
        using var closed = new CancellationTokenSource();
        var job = Job(1);
        Found(job);
        Analyzed(job, true);
        _apply.Setup(a => a.TryApplyAsync(_page.Object, job))
            .Callback(() => { closed.Cancel(); _jobs.FailTimes = 1; })
            .ReturnsAsync(new EasyApplyResult(EasyApplyOutcome.SubmissionUnconfirmed));

        // Act
        var exception = await Record.ExceptionAsync(() => CreateSut().RunAsync(_page.Object, _searchPreference, closed.Token));

        // Assert: never sent twice
        Assert.IsAssignableFrom<OperationCanceledException>(exception);
        Assert.Equal(JobStatus.ManualPending, Stored(job).Status);
        Assert.Equal(PendingReasonCode.SubmissionUnconfirmed, Stored(job).PendingReasonCode);
    }

    [Fact]
    public async Task RunAsync_ShouldCountAnAttempt_WhenTheJobPageDoesNotOpen_AndLeaveItToTheUserOnTheThird()
    {
        // Arrange
        var job = Job(1);
        Found(job);
        Analyzed(job, true);
        _page.Setup(p => p.GotoAsync(job.JobUrl, It.IsAny<PageGotoOptions?>())).ThrowsAsync(new PlaywrightException(SECRET_DETAIL));

        // Act
        await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);
        var afterOne = (Stored(job).Status, Stored(job).ProcessingAttempts);
        await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);
        await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert
        Assert.Equal((JobStatus.AutoApply, 1), afterOne);
        Assert.Equal(JobStatus.ManualPending, Stored(job).Status);
        Assert.Equal(PendingReasonCode.RepeatedTechnicalError, Stored(job).PendingReasonCode);
        Assert.DoesNotContain("11999998888", Stored(job).Reason);
    }

    [Fact]
    public async Task RunAsync_ShouldGoOnCleanly_AfterAPendingJob_WithoutCountingItInTheLimit()
    {
        // Arrange
        _maxApplications = 1;
        var first = Job(1);
        var pending = Job(2);
        var third = Job(3);
        Found(first, pending, third);
        Analyzed(first, true);
        Analyzed(pending, true);
        Analyzed(third, true);
        _apply.Setup(a => a.TryApplyAsync(_page.Object, first)).ReturnsAsync(new EasyApplyResult(EasyApplyOutcome.TechnicalError) { DiscardConfirmed = true });
        _apply.Setup(a => a.TryApplyAsync(_page.Object, pending)).ReturnsAsync(new EasyApplyResult(EasyApplyOutcome.AnswersRejected)
        {
            Step = 1, DiscardConfirmed = false, Questions = [new FormQuestion("Years?", FormFieldType.Number, [])]
        });
        _apply.Setup(a => a.TryApplyAsync(_page.Object, third)).ReturnsAsync(SENT);

        // Act
        await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);
        await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert
        Assert.Equal(JobStatus.ManualPending, Stored(pending).Status);
        Assert.True(Stored(pending).DiscardUnconfirmed);
        Assert.Equal(JobStatus.Applied, Stored(third).Status);
        Assert.Null(Stored(third).PendingReasonCode);
        Assert.False(Stored(third).DiscardUnconfirmed);
        Assert.Equal(Stored(pending).UserJobId, Assert.Single(_jobs.Questions).UserJobId);
        _apply.Verify(a => a.TryApplyAsync(_page.Object, pending), Times.Once);
    }

    /// <summary>The real tracking service, with an invalid status change when the given job is analyzed.</summary>
    private IJobTrackingService BuggedFor(JobListing bugged)
    {
        var real = new JobTrackingService(_jobs, NullLogger<JobTrackingService>.Instance);
        var tracking = new Mock<IJobTrackingService>();
        tracking.Setup(t => t.TrackFoundAsync(It.IsAny<JobListing>(), It.IsAny<long>()))
            .Returns((JobListing listing, long searchId) => real.TrackFoundAsync(listing, searchId));
        tracking.Setup(t => t.RecordAnalysisAsync(It.IsAny<UserJob>(), It.IsAny<bool>(), It.IsAny<CompatibilityResult>()))
            .Returns((UserJob job, bool shouldApply, CompatibilityResult result) => job.JobUrl == bugged.JobUrl
                ? Task.FromException(new InvalidJobTransitionException(job.UserJobId, job.Status, JobStatus.Applied))
                : real.RecordAnalysisAsync(job, shouldApply, result));
        tracking.Setup(t => t.RecordDecisionAsync(It.IsAny<UserJob>(), It.IsAny<CloudJobDecision>()))
            .Returns((UserJob job, CloudJobDecision decision) => real.RecordDecisionAsync(job, decision));
        tracking.Setup(t => t.RecordApplicationAsync(It.IsAny<UserJob>(), It.IsAny<EasyApplyResult>()))
            .Returns((UserJob job, EasyApplyResult result) => real.RecordApplicationAsync(job, result));
        tracking.Setup(t => t.RecordErrorAsync(It.IsAny<UserJob>()))
            .Returns((UserJob job) => real.RecordErrorAsync(job));
        return tracking.Object;
    }

    [Theory]
    [InlineData("https://example.com/apply")]
    [InlineData(null)]
    public async Task RunAsync_ShouldStoreTheAddressOfACompatibleExternalJob(string? url)
    {
        var external = Job(1, easyApply: false);
        var incompatible = Job(2, easyApply: false);
        Found(external, incompatible);
        Analyzed(external, true);
        Analyzed(incompatible, false);
        _applyUrls.Setup(a => a.GetApplyUrlAsync(_page.Object, external, It.IsAny<CancellationToken>())).ReturnsAsync(url);

        await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        Assert.Equal(JobStatus.ManualPending, Stored(external).Status);
        Assert.Equal(url, Stored(external).ExternalApplyUrl);
        _applyUrls.Verify(a => a.GetApplyUrlAsync(_page.Object, incompatible, It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RunAsync_ShouldRouteAgainWithoutANewAnalysis_WhenCancelledWhileReadingTheAddress()
    {
        using var closed = new CancellationTokenSource();
        var job = Job(1, easyApply: false);
        Found(job);
        Analyzed(job, true);
        _applyUrls.Setup(a => a.GetApplyUrlAsync(_page.Object, job, It.IsAny<CancellationToken>()))
            .Callback(closed.Cancel).ReturnsAsync((string?)null);

        var exception = await Record.ExceptionAsync(() => CreateSut().RunAsync(_page.Object, _searchPreference, closed.Token));

        Assert.IsAssignableFrom<OperationCanceledException>(exception);
        Assert.Equal(JobStatus.Analyzed, Stored(job).Status);

        _applyUrls.Setup(a => a.GetApplyUrlAsync(_page.Object, job, It.IsAny<CancellationToken>()))
            .ReturnsAsync("https://example.com/apply");
        await CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        Assert.Equal(JobStatus.ManualPending, Stored(job).Status);
        Assert.Equal("https://example.com/apply", Stored(job).ExternalApplyUrl);
        _analyzer.Verify(a => a.EvaluateJobAsync(job, 0.75), Times.Once);
    }

    /// <summary>The search without the filter gives these jobs, honoring the skip question like the real one.</summary>
    private List<string> Unfiltered(params JobListing[] jobs)
    {
        var opened = new List<string>();
        _search.Setup(s => s.CollectAllKindsAsync(_page.Object, It.IsAny<int>(), It.IsAny<Func<string, Task<bool>>>(), It.IsAny<Func<bool>>(),
                It.IsAny<CancellationToken>()))
            .Returns((IPage _, int _, Func<string, Task<bool>> shouldSkip, Func<bool> shouldStop, CancellationToken _) => Give(shouldSkip, shouldStop));
        return opened;

        async IAsyncEnumerable<JobListing> Give(Func<string, Task<bool>> shouldSkip, Func<bool> shouldStop)
        {
            foreach (var job in jobs)
            {
                if (shouldStop())
                    yield break;
                if (await shouldSkip(job.JobUrl))
                    continue;
                opened.Add(job.JobUrl);
                yield return job;
            }
        }
    }

    private static JobListing External(int id) => Job(id, easyApply: false);

    private Task<CloudBotRunResult> RunCycleAsync() =>
        CreateSut().RunAsync(_page.Object, _searchPreference, CancellationToken.None);

    private void Track(JobListing listing, JobStatus status) => _jobs.Jobs.Add(new UserJob
    {
        UserJobId = 1000 + _jobs.Jobs.Count, UserId = 5, JobUrl = listing.JobUrl, Status = status, ShouldApply = true
    });

    [Fact]
    public async Task RunAsync_ShouldApplyFirst_ThenHandleTheExternalJobs_OutsideTheApplicationLimit()
    {
        // Arrange: the limit of applications is already used by the first search
        var easy = Job(1);
        var external = External(2);
        Found(easy);
        Unfiltered(external);
        Analyzed(easy, true);
        Analyzed(external, true);
        _maxApplications = 1;
        var order = new List<string>();
        _apply.Setup(a => a.TryApplyAsync(_page.Object, easy)).Callback(() => order.Add("apply")).ReturnsAsync(SENT);
        _applyUrls.Setup(a => a.GetApplyUrlAsync(_page.Object, external, It.IsAny<CancellationToken>()))
            .Callback(() => order.Add("url")).ReturnsAsync("https://example.com/apply");

        // Act
        await RunCycleAsync();

        // Assert
        Assert.Equal(["apply", "url"], order);
        Assert.Equal(JobStatus.ManualPending, Stored(external).Status);
    }

    [Fact]
    public async Task RunAsync_ShouldNotLetFinishedJobsUseTheLimitOfNewExternalOnes()
    {
        // Arrange: 10 jobs waiting for the user at the top, then more new ones than the limit
        var waiting = Enumerable.Range(1, 10).Select(External).ToList();
        waiting.ForEach(j => Track(j, JobStatus.ManualPending));
        var news = Enumerable.Range(11, 12).Select(External).ToList();
        var halfWay = External(30);
        Track(halfWay, JobStatus.Analyzed);
        Found();
        var opened = Unfiltered([.. waiting, halfWay, .. news]);
        news.ForEach(j => Analyzed(j, true));

        // Act
        await RunCycleAsync();

        // Assert: the half-way one is resumed without counting; finished ones are not opened nor analyzed
        Assert.Equal([halfWay.JobUrl, .. news.Take(10).Select(j => j.JobUrl)], opened);
        Assert.Equal(JobStatus.ManualPending, Stored(halfWay).Status);
        Assert.Equal(JobStatus.ManualPending, Stored(news[9]).Status);
        _analyzer.Verify(a => a.EvaluateJobAsync(It.IsAny<JobListing>(), It.IsAny<double>()), Times.Exactly(10));
    }

    [Fact]
    public async Task RunAsync_ShouldIgnoreEasyApplyAndNewUnknownJobs_InTheSecondSearch()
    {
        Found();
        Unfiltered(Job(1), UnknownJob(2));

        await RunCycleAsync();

        Assert.Empty(_jobs.Jobs);
    }

    [Fact]
    public async Task RunAsync_ShouldCountOneAttemptPerRun_ForAJobSeenByBothSearches()
    {
        var job = UnknownJob(1);
        Found(job);
        var opened = Unfiltered(job);
        Analyzed(job, true);

        await RunCycleAsync();

        Assert.Empty(opened);
        Assert.Equal(1, Stored(job).ProcessingAttempts);
    }

    [Fact]
    public async Task RunAsync_ShouldEndAsDone_WhenTheSecondSearchFails()
    {
        var easy = Job(1);
        Found(easy);
        Analyzed(easy, true);
        _apply.Setup(a => a.TryApplyAsync(_page.Object, easy)).ReturnsAsync(SENT);
        _search.Setup(s => s.CollectAllKindsAsync(_page.Object, It.IsAny<int>(), It.IsAny<Func<string, Task<bool>>>(), It.IsAny<Func<bool>>(),
                It.IsAny<CancellationToken>()))
            .Throws(new PlaywrightException(SECRET_DETAIL));

        var result = await RunCycleAsync();

        Assert.Null(result.SkipReason);
        Assert.Equal(JobStatus.Applied, Stored(easy).Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RunAsync_ShouldStartNoExternalJob_AfterTheDeadline(bool expiresDuringTheSearch)
    {
        // Arrange
        var clock = new ManualTimeProvider();
        var run = new CloudRunContext();
        run.Configure(_searchPreference, "# CV", null, null, new CloudBrowserSettings(), clock.GetUtcNow().AddMinutes(1), clock);
        var first = External(1);
        var second = External(2);
        Found();
        var opened = Unfiltered(first, second);
        Analyzed(first, true);
        if (expiresDuringTheSearch)
            _applyUrls.Setup(a => a.GetApplyUrlAsync(_page.Object, first, It.IsAny<CancellationToken>()))
                .Callback(() => clock.Advance(TimeSpan.FromMinutes(2))).ReturnsAsync((string?)null);
        else
            clock.Advance(TimeSpan.FromMinutes(2));

        // Act
        await CreateSut(run: run).RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert
        Assert.Equal(expiresDuringTheSearch ? 2 : 0, opened.Count);
        // The second one was collected in time: it is kept for the next run.
        Assert.Equal(expiresDuringTheSearch ? [JobStatus.ManualPending, JobStatus.Found] : [], _jobs.Jobs.Select(j => j.Status));
    }

    [Fact]
    public async Task RunAsync_ShouldCollectForHalfOfTheTimeLeft_AndProcessWhatItCollected()
    {
        // Arrange: 10 minutes left; opening each job takes 3
        var clock = new ManualTimeProvider();
        var run = new CloudRunContext();
        run.Configure(_searchPreference, "# CV", null, null, new CloudBrowserSettings(), clock.GetUtcNow().AddMinutes(10), clock);
        var jobs = Enumerable.Range(1, 4).Select(External).ToList();
        jobs.ForEach(j => Analyzed(j, true));
        Found();
        _search.Setup(s => s.CollectAllKindsAsync(_page.Object, It.IsAny<int>(), It.IsAny<Func<string, Task<bool>>>(), It.IsAny<Func<bool>>(),
                It.IsAny<CancellationToken>()))
            .Returns((IPage _, int _, Func<string, Task<bool>> _, Func<bool> shouldStop, CancellationToken _) => Give(shouldStop));

        // Act
        await CreateSut(run: run).RunAsync(_page.Object, _searchPreference, CancellationToken.None);

        // Assert
        Assert.Equal([JobStatus.ManualPending, JobStatus.ManualPending], _jobs.Jobs.Select(j => j.Status));

        async IAsyncEnumerable<JobListing> Give(Func<bool> shouldStop)
        {
            foreach (var job in jobs)
            {
                if (shouldStop())
                    yield break;
                await Task.Yield();
                clock.Advance(TimeSpan.FromMinutes(3));
                yield return job;
            }
        }
    }

    [Fact]
    public async Task RunAsync_ShouldPropagateACancellationDuringTheSecondSearch()
    {
        using var closed = new CancellationTokenSource();
        Found();
        _search.Setup(s => s.CollectAllKindsAsync(_page.Object, It.IsAny<int>(), It.IsAny<Func<string, Task<bool>>>(), It.IsAny<Func<bool>>(),
                It.IsAny<CancellationToken>()))
            .Callback(closed.Cancel)
            .Throws(new PlaywrightException("Target page, context or browser has been closed"));

        var exception = await Record.ExceptionAsync(() => CreateSut().RunAsync(_page.Object, _searchPreference, closed.Token));

        Assert.IsType<PlaywrightException>(exception);
    }
}
