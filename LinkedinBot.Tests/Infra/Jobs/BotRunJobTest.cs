using System.Reflection;
using Hangfire;
using Hangfire.Storage;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Saas.AppServices;
using LinkedinBot.Infra.Saas.Jobs;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace LinkedinBot.Tests.Infra.Jobs;

public class BotRunJobTest
{
    private readonly CurrentUserContext _currentUser = new();
    private readonly Mock<IBotRunService> _runs = new();
    private readonly BotRunJob _sut;

    public BotRunJobTest()
    {
        _sut = new BotRunJob(_currentUser, _runs.Object, Options.Create(new BotQueueSettings()), NullLogger<BotRunJob>.Instance);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldSetTheRunsUser_BeforeExecutingUnderTheUserLock()
    {
        // Arrange
        var events = new List<string>();
        var userLock = new Mock<IDisposable>();
        userLock.Setup(l => l.Dispose()).Callback(() => events.Add("unlock"));
        _runs.Setup(r => r.ExecuteAsync(7, 2, It.IsAny<CancellationToken>()))
            .Callback(() => events.Add($"execute as {_currentUser.UserId}"))
            .Returns(Task.CompletedTask);

        // Act
        await _sut.ExecuteAsync(7, userId: 5, attempt: 2, () => { events.Add($"lock as {_currentUser.UserId}"); return userLock.Object; }, CancellationToken.None);

        // Assert
        Assert.Equal(["lock as 5", "execute as 5", "unlock"], events);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldRecordTheFailedAttempt_WhenTheUserLockIsNotAcquired()
    {
        // Arrange
        var lockTimeout = new DistributedLockTimeoutException("linkedinbot:bot-user:5");

        // Act
        var exception = await Record.ExceptionAsync(() =>
            _sut.ExecuteAsync(7, userId: 5, attempt: 3, () => throw lockTimeout, CancellationToken.None));

        // Assert
        Assert.Same(lockTimeout, exception);
        _runs.Verify(r => r.RecordFailedAttemptAsync(7, 3), Times.Once);
        _runs.Verify(r => r.ExecuteAsync(It.IsAny<long>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldRethrowTheRunFailure_SoHangfireRetriesIt()
    {
        // Arrange
        _runs.Setup(r => r.ExecuteAsync(7, 1, It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("boom"));

        // Act
        var exception = await Record.ExceptionAsync(() =>
            _sut.ExecuteAsync(7, userId: 5, attempt: 1, () => Mock.Of<IDisposable>(), CancellationToken.None));

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
    }

    [Fact]
    public async Task RunAsync_ShouldRequireHangfiresContext()
    {
        // Act
        var exception = await Record.ExceptionAsync(() => _sut.RunAsync(7, 5, null, CancellationToken.None));

        // Assert
        Assert.IsType<ArgumentNullException>(exception);
    }

    [Fact]
    public void RunAsync_ShouldRunOnTheBotQueue()
    {
        // Act
        var queue = typeof(BotRunJob).GetMethod(nameof(BotRunJob.RunAsync))!.GetCustomAttribute<QueueAttribute>();

        // Assert
        Assert.Equal(BotQueueSettings.BOT_RUN_QUEUE, queue!.Queue);
    }

    [Fact]
    public void LockResource_ShouldBePerUser()
    {
        // Assert
        Assert.NotEqual(BotRunJob.LockResource(1), BotRunJob.LockResource(2));
        Assert.Equal(BotRunJob.LockResource(1), BotRunJob.LockResource(1));
    }
}
