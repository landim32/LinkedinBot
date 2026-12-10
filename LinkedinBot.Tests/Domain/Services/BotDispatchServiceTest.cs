using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.Domain.Saas.Services;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace LinkedinBot.Tests.Domain.Services;

public class BotDispatchServiceTest
{
    private readonly Mock<IBotQueueStoreAppService> _store = new();
    private readonly Mock<IBotJobQueueAppService> _queue = new();
    private readonly BotQueueSettings _settings = new() { MaxDispatchPerMinute = 50 };
    private readonly BotDispatchService _sut;
    private long _nextRunId;

    public BotDispatchServiceTest()
    {
        _store.Setup(s => s.TryAddRunAsync(It.IsAny<BotRun>()))
            .Callback<BotRun>(r => r.BotRunId = ++_nextRunId)
            .ReturnsAsync(true);
        _queue.Setup(q => q.Enqueue(It.IsAny<long>(), It.IsAny<long>())).Returns<long, long>((run, _) => $"job-{run}");
        _sut = new BotDispatchService(_store.Object, _queue.Object, Options.Create(_settings), NullLogger<BotDispatchService>.Instance);
    }

    private void Due(params DueSearch[] searches) =>
        _store.Setup(s => s.ListDueAsync(It.IsAny<DateTime>(), _settings.MaxDispatchPerMinute)).ReturnsAsync(searches.ToList());

    [Fact]
    public async Task DispatchDueAsync_ShouldQueueOneRunPerDueSearch_AndMoveItsNextRun()
    {
        // Arrange
        Due(new DueSearch(5, 10, 30), new DueSearch(6, 20, 60));
        var before = DateTime.UtcNow;

        // Act
        var queued = await _sut.DispatchDueAsync();

        // Assert
        Assert.Equal(2, queued);
        _queue.Verify(q => q.Enqueue(1, 5), Times.Once);
        _queue.Verify(q => q.Enqueue(2, 6), Times.Once);
        _store.Verify(s => s.UpdateRunAsync(It.Is<BotRun>(r => r.JobId == "job-1" && r.Status == BotRunStatus.Queued)), Times.Once);
        _store.Verify(s => s.SetNextRunAsync(10, It.Is<DateTime>(d => d >= before.AddMinutes(30) && d <= DateTime.UtcNow.AddMinutes(30))), Times.Once);
        _store.Verify(s => s.SetNextRunAsync(20, It.Is<DateTime>(d => d >= before.AddMinutes(60))), Times.Once);
    }

    [Fact]
    public async Task DispatchDueAsync_ShouldAbandonRunsOlderThanTheLongestPossibleRun()
    {
        // Arrange
        Due();
        DateTime? cutoff = null;
        _store.Setup(s => s.AbandonStaleRunsAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>()))
            .Callback<DateTime, DateTime>((queuedBefore, _) => cutoff = queuedBefore)
            .ReturnsAsync(2);
        var before = DateTime.UtcNow;

        // Act
        await _sut.DispatchDueAsync();

        // Assert
        var after = DateTime.UtcNow;
        Assert.NotNull(cutoff);
        Assert.InRange(cutoff.Value, before - _settings.MaxRunLifetime(), after - _settings.MaxRunLifetime());
    }

    [Fact]
    public async Task DispatchDueAsync_ShouldSkipTheSearch_WhenTheUserAlreadyHasAnActiveRun()
    {
        // Arrange
        Due(new DueSearch(5, 10, 30));
        _store.Setup(s => s.TryAddRunAsync(It.IsAny<BotRun>())).ReturnsAsync(false);

        // Act
        var queued = await _sut.DispatchDueAsync();

        // Assert
        Assert.Equal(0, queued);
        _queue.Verify(q => q.Enqueue(It.IsAny<long>(), It.IsAny<long>()), Times.Never);
        _store.Verify(s => s.SetNextRunAsync(It.IsAny<long>(), It.IsAny<DateTime>()), Times.Never);
    }

    [Fact]
    public async Task DispatchDueAsync_ShouldContinueTheBatch_WhenOneEnqueueFails()
    {
        // Arrange
        Due(new DueSearch(5, 10, 30), new DueSearch(6, 20, 60));
        _queue.Setup(q => q.Enqueue(1, 5)).Throws(new InvalidOperationException("storage down"));

        // Act
        var queued = await _sut.DispatchDueAsync();

        // Assert
        Assert.Equal(1, queued);
        _store.Verify(s => s.DeleteRunAsync(It.Is<BotRun>(r => r.BotRunId == 1)), Times.Once);
        // The failed search keeps its next run, so the next dispatch tries it again.
        _store.Verify(s => s.SetNextRunAsync(10, It.IsAny<DateTime>()), Times.Never);
        _store.Verify(s => s.SetNextRunAsync(20, It.IsAny<DateTime>()), Times.Once);
        _queue.Verify(q => q.Enqueue(2, 6), Times.Once);
    }

    [Fact]
    public async Task DispatchDueAsync_ShouldContinueTheBatch_WhenCreatingARunFails()
    {
        // Arrange
        Due(new DueSearch(5, 10, 30), new DueSearch(6, 20, 60));
        _store.SetupSequence(s => s.TryAddRunAsync(It.IsAny<BotRun>()))
            .ThrowsAsync(new InvalidOperationException("db"))
            .ReturnsAsync(true);

        // Act
        var queued = await _sut.DispatchDueAsync();

        // Assert
        Assert.Equal(1, queued);
        _store.Verify(s => s.SetNextRunAsync(20, It.IsAny<DateTime>()), Times.Once);
    }

    [Fact]
    public async Task DispatchDueAsync_ShouldNotFail_WhenRemovingAnUnqueuedRunFails()
    {
        // Arrange
        Due(new DueSearch(5, 10, 30));
        _queue.Setup(q => q.Enqueue(It.IsAny<long>(), It.IsAny<long>())).Throws(new InvalidOperationException("storage down"));
        _store.Setup(s => s.DeleteRunAsync(It.IsAny<BotRun>())).ThrowsAsync(new InvalidOperationException("db down"));

        // Act
        var exception = await Record.ExceptionAsync(() => _sut.DispatchDueAsync());

        // Assert
        Assert.Null(exception);
    }

    [Fact]
    public async Task DispatchDueAsync_ShouldStop_WhenCancelled()
    {
        // Arrange
        Due(new DueSearch(5, 10, 30));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        // Act
        var exception = await Record.ExceptionAsync(() => _sut.DispatchDueAsync(cancellation.Token));

        // Assert
        Assert.IsAssignableFrom<OperationCanceledException>(exception);
        _queue.Verify(q => q.Enqueue(It.IsAny<long>(), It.IsAny<long>()), Times.Never);
    }
}
