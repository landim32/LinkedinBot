using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.Domain.Saas.Services;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace LinkedinBot.Tests.Domain.Services;

public class BotRunServiceTest
{
    private const string SECRET_DETAIL = "Npgsql: password=hunter2 at host db";

    private readonly Mock<IBotRunRepository> _runs = new();
    private readonly Mock<ISearchPreferenceRepository> _searches = new();
    private readonly Mock<IBotStateRepository> _states = new();
    private readonly Mock<ICloudBotRunAppService> _runner = new();
    private readonly BotQueueSettings _settings = new() { MaxAttempts = 3, RunTimeoutMinutes = 30 };
    private readonly BotRunService _sut;
    private readonly BotRun _run = new() { BotRunId = 1, UserId = 5, SearchPreferenceId = 10, Status = BotRunStatus.Queued };

    public BotRunServiceTest()
    {
        _runs.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(_run);
        _searches.Setup(r => r.GetByIdAsync(10)).ReturnsAsync(new SearchPreference { SearchPreferenceId = 10, UserId = 5, Enabled = true });
        _runner.Setup(r => r.RunAsync(10, It.IsAny<CancellationToken>())).ReturnsAsync(CloudBotRunResult.Done);
        _sut = new BotRunService(_runs.Object, _searches.Object, _states.Object, _runner.Object,
            Options.Create(_settings), NullLogger<BotRunService>.Instance);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldRunTheCycleAndSucceed()
    {
        // Act
        await _sut.ExecuteAsync(1, attempt: 1, CancellationToken.None);

        // Assert
        Assert.Equal(BotRunStatus.Succeeded, _run.Status);
        Assert.Equal(1, _run.Attempts);
        Assert.NotNull(_run.StartedAt);
        Assert.NotNull(_run.FinishedAt);
        Assert.Null(_run.Reason);
        _runner.Verify(r => r.RunAsync(10, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldSkip_WhenTheCycleReportsASkipReason()
    {
        // Arrange
        _runner.Setup(r => r.RunAsync(10, It.IsAny<CancellationToken>())).ReturnsAsync(CloudBotRunResult.Skip("Session expired."));

        // Act
        await _sut.ExecuteAsync(1, attempt: 1, CancellationToken.None);

        // Assert
        Assert.Equal(BotRunStatus.Skipped, _run.Status);
        Assert.Equal("Session expired.", _run.Reason);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldIgnore_WhenTheRunIsNotFoundOrNoLongerActive()
    {
        // Arrange
        _run.Status = BotRunStatus.DeadLetter;

        // Act
        await _sut.ExecuteAsync(1, attempt: 1, CancellationToken.None);
        await _sut.ExecuteAsync(2, attempt: 1, CancellationToken.None);

        // Assert
        _runner.Verify(r => r.RunAsync(It.IsAny<long>(), It.IsAny<CancellationToken>()), Times.Never);
        _runs.Verify(r => r.UpdateAsync(It.IsAny<BotRun>()), Times.Never);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExecuteAsync_ShouldSkip_WhenTheSearchWasDeletedOrDisabled(bool deleted)
    {
        // Arrange
        if (deleted)
            _run.SearchPreferenceId = null;
        else
            _searches.Setup(r => r.GetByIdAsync(10)).ReturnsAsync(new SearchPreference { SearchPreferenceId = 10, Enabled = false });

        // Act
        await _sut.ExecuteAsync(1, attempt: 1, CancellationToken.None);

        // Assert
        Assert.Equal(BotRunStatus.Skipped, _run.Status);
        Assert.Equal(BotRun.REASON_SEARCH_UNAVAILABLE, _run.Reason);
        _runner.Verify(r => r.RunAsync(It.IsAny<long>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(LinkedInAccess.SessionExpired, BotRun.REASON_SESSION_EXPIRED)]
    [InlineData(LinkedInAccess.VerificationRequired, BotRun.REASON_VERIFICATION_REQUIRED)]
    [InlineData(LinkedInAccess.LoginRefused, BotRun.REASON_LOGIN_REFUSED)]
    [InlineData(LinkedInAccess.Unconfirmed, BotRun.REASON_ACCESS_UNCONFIRMED_PAUSED)]
    public async Task ExecuteAsync_ShouldSkip_WithoutRunning_WhenTheAccessWasLost(LinkedInAccess lost, string reason)
    {
        // Arrange
        _states.Setup(r => r.GetAsync()).ReturnsAsync(new BotState { AccessLostAt = DateTime.UtcNow, AccessLostReason = lost });

        // Act
        await _sut.ExecuteAsync(1, attempt: 1, CancellationToken.None);

        // Assert
        Assert.Equal(BotRunStatus.Skipped, _run.Status);
        Assert.Equal(reason, _run.Reason);
        _runner.Verify(r => r.RunAsync(It.IsAny<long>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldSkip_WhenTheUserPausedTheBot()
    {
        // Arrange
        _states.Setup(r => r.GetAsync()).ReturnsAsync(new BotState { Paused = true });

        // Act
        await _sut.ExecuteAsync(1, attempt: 2, CancellationToken.None);

        // Assert
        Assert.Equal(BotRunStatus.Skipped, _run.Status);
        Assert.Equal(BotRun.REASON_PAUSED, _run.Reason);
        _runner.Verify(r => r.RunAsync(It.IsAny<long>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldMarkRetrying_AndNeverStoreTheExceptionMessage()
    {
        // Arrange
        _runner.Setup(r => r.RunAsync(10, It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException(SECRET_DETAIL));

        // Act
        var exception = await Record.ExceptionAsync(() => _sut.ExecuteAsync(1, attempt: 1, CancellationToken.None));

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
        Assert.Equal(BotRunStatus.Retrying, _run.Status);
        Assert.Equal(BotRun.REASON_FAILED_WILL_RETRY, _run.Reason);
        Assert.Null(_run.FinishedAt);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldMoveToDeadLetter_OnTheLastAttempt()
    {
        // Arrange
        _runner.Setup(r => r.RunAsync(10, It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException(SECRET_DETAIL));

        // Act
        var exception = await Record.ExceptionAsync(() => _sut.ExecuteAsync(1, attempt: 3, CancellationToken.None));

        // Assert
        Assert.NotNull(exception);
        Assert.Equal(BotRunStatus.DeadLetter, _run.Status);
        Assert.Equal(BotRun.REASON_FAILED, _run.Reason);
        Assert.Equal(3, _run.Attempts);
        Assert.NotNull(_run.FinishedAt);
        Assert.DoesNotContain("hunter2", _run.Reason);
    }

    [Theory]
    [InlineData(1, BotRunStatus.Retrying, BotRun.REASON_TIMED_OUT_WILL_RETRY)]
    [InlineData(3, BotRunStatus.DeadLetter, BotRun.REASON_TIMED_OUT)]
    public async Task ExecuteAsync_ShouldRecordATimeout(int attempt, BotRunStatus status, string reason)
    {
        // Arrange (the run's own timeout, not the worker's shutdown)
        _runner.Setup(r => r.RunAsync(10, It.IsAny<CancellationToken>())).ThrowsAsync(new OperationCanceledException());

        // Act
        await Record.ExceptionAsync(() => _sut.ExecuteAsync(1, attempt, CancellationToken.None));

        // Assert
        Assert.Equal(status, _run.Status);
        Assert.Equal(reason, _run.Reason);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldRequeueWithoutCountingAFailure_WhenTheWorkerShutsDown()
    {
        // Arrange
        using var shutdown = new CancellationTokenSource();
        _runner.Setup(r => r.RunAsync(10, It.IsAny<CancellationToken>()))
            .Returns<long, CancellationToken>((_, _) => { shutdown.Cancel(); throw new OperationCanceledException(shutdown.Token); });

        // Act
        var exception = await Record.ExceptionAsync(() => _sut.ExecuteAsync(1, attempt: 1, shutdown.Token));

        // Assert
        Assert.IsAssignableFrom<OperationCanceledException>(exception);
        Assert.Equal(BotRunStatus.Queued, _run.Status);
        Assert.Null(_run.Reason);
    }

    [Theory]
    [InlineData(1, BotRunStatus.Retrying, BotRun.REASON_FAILED_WILL_RETRY)]
    [InlineData(3, BotRunStatus.DeadLetter, BotRun.REASON_FAILED)]
    public async Task RecordFailedAttemptAsync_ShouldNeverLeaveTheRunQueued(int attempt, BotRunStatus status, string reason)
    {
        // Act
        await _sut.RecordFailedAttemptAsync(1, attempt);

        // Assert
        Assert.Equal(status, _run.Status);
        Assert.Equal(reason, _run.Reason);
        Assert.Equal(attempt, _run.Attempts);
        _runs.Verify(r => r.UpdateAsync(_run), Times.Once);
    }

    [Fact]
    public async Task RecordFailedAttemptAsync_ShouldIgnoreARunThatIsNoLongerActive()
    {
        // Arrange
        _run.Status = BotRunStatus.Succeeded;

        // Act
        await _sut.RecordFailedAttemptAsync(1, attempt: 3);

        // Assert
        Assert.Equal(BotRunStatus.Succeeded, _run.Status);
        _runs.Verify(r => r.UpdateAsync(It.IsAny<BotRun>()), Times.Never);
    }
}
