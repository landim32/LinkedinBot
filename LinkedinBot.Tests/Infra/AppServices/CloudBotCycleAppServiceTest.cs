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
    private readonly Mock<IJobAnalyzerService> _analyzer = new();
    private readonly InMemoryUserJobRepository _jobs = new();
    private readonly Mock<IPage> _page = new();
    private readonly SearchPreference _searchPreference = new() { SearchPreferenceId = 7, UserId = 5, CompatibilityThreshold = 0.75 };
    private LinkedInCredentials? _credentials;
    private int _maxApplications = 10;

    public CloudBotCycleAppServiceTest()
    {
        _page.SetupGet(p => p.Url).Returns("https://www.linkedin.com/feed/");
        _page.Setup(p => p.GotoAsync(It.IsAny<string>(), It.IsAny<PageGotoOptions?>())).ReturnsAsync((IResponse?)null);
        _search.Setup(s => s.CollectJobsAsync(_page.Object)).ReturnsAsync([]);
    }

    /// <summary>The cycle as resolved in a run scope: the run context configured with the user's settings.</summary>
    private CloudBotCycleAppService CreateSut(IJobTrackingService? tracking = null, ILogger<CloudBotCycleAppService>? logger = null)
    {
        var run = new CloudRunContext();
        run.Configure(_searchPreference, "# CV", _credentials, null, new CloudBrowserSettings { MaxApplicationsPerRun = _maxApplications });
        return new CloudBotCycleAppService(_auth.Object, _search.Object, _apply.Object, _analyzer.Object,
            new CloudJobRoutingService(), tracking ?? new JobTrackingService(_jobs, NullLogger<JobTrackingService>.Instance),
            run, logger ?? NullLogger<CloudBotCycleAppService>.Instance)
        {
            Pause = (_, _) => TimeSpan.Zero,
            RetryDelay = _ => TimeSpan.Zero
        };
    }

    private static JobListing Job(int id, bool easyApply = true) =>
        new() { JobUrl = $"https://www.linkedin.com/jobs/view/{id}/", Title = $"Job {id}", Company = "ACME", IsEasyApply = easyApply };

    private void Found(params JobListing[] jobs) => _search.Setup(s => s.CollectJobsAsync(_page.Object)).ReturnsAsync(jobs.ToList());

    private void Analyzed(JobListing job, bool shouldApply, string reasoning = "AI reasoning") =>
        _analyzer.Setup(a => a.EvaluateJobAsync(job, 0.75))
            .ReturnsAsync((shouldApply, new CompatibilityResult { IsCompatible = shouldApply, ConfidenceScore = 0.8, Reasoning = reasoning }));

    private UserJob Stored(JobListing listing) => _jobs.Jobs.Single(j => j.JobUrl == listing.JobUrl);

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
    [InlineData("https://www.linkedin.com/feed/", true)]
    [InlineData("https://linkedin.com/feed", true)]
    [InlineData("https://www.linkedin.com/login", false)]
    [InlineData("https://evil.example/feed/?linkedin.com", false)]
    [InlineData("not a url", false)]
    public void IsFeed_ShouldOnlyAcceptTheLinkedInFeed(string url, bool expected) =>
        Assert.Equal(expected, CloudBotCycleAppService.IsFeed(url));
}
