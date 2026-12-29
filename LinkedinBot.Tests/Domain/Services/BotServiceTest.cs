using LinkedinBot.DTO.Models;
using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.Domain.Saas.Services;
using LinkedinBot.DTO.Exceptions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace LinkedinBot.Tests.Domain.Services;

public class BotServiceTest
{
    private readonly Mock<IBotStateRepository> _states = new();
    private readonly Mock<IBotRunRepository> _runs = new();
    private readonly Mock<ISearchPreferenceRepository> _searches = new();
    private readonly BotService _sut;

    public BotServiceTest()
    {
        _runs.Setup(r => r.ListRecentAsync(It.IsAny<int>())).ReturnsAsync([]);
        _searches.Setup(r => r.ListAsync()).ReturnsAsync([]);
        _sut = new BotService(_states.Object, _runs.Object, _searches.Object, NullLogger<BotService>.Instance);
    }

    [Fact]
    public async Task GetStatusAsync_ShouldReportRunning_WhenTheUserNeverPaused()
    {
        // Act
        var status = await _sut.GetStatusAsync();

        // Assert
        Assert.False(status.Paused);
        Assert.Null(status.PausedAt);
        Assert.Empty(status.Searches);
        Assert.Empty(status.RecentRuns);
    }

    [Fact]
    public async Task GetStatusAsync_ShouldMapSearchesAndTheLatestRuns()
    {
        // Arrange
        var next = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        _searches.Setup(r => r.ListAsync()).ReturnsAsync([
            new SearchPreference { SearchPreferenceId = 3, Name = "Backend", Enabled = true, SearchIntervalMinutes = 30, NextRunAt = next }
        ]);
        _runs.Setup(r => r.ListRecentAsync(BotService.RECENT_RUNS)).ReturnsAsync([
            new BotRun
            {
                BotRunId = 9, SearchPreferenceId = 3, Status = BotRunStatus.DeadLetter, Attempts = 3,
                Reason = BotRun.REASON_FAILED, QueuedAt = next, StartedAt = next, FinishedAt = next
            }
        ]);

        // Act
        var status = await _sut.GetStatusAsync();

        // Assert
        var search = Assert.Single(status.Searches);
        Assert.Equal(3, search.SearchPreferenceId);
        Assert.Equal("Backend", search.Name);
        Assert.True(search.Enabled);
        Assert.Equal(30, search.SearchIntervalMinutes);
        Assert.Equal(next, search.NextRunAt);
        var run = Assert.Single(status.RecentRuns);
        Assert.Equal(9, run.BotRunId);
        Assert.Equal(3, run.SearchPreferenceId);
        Assert.Equal("DeadLetter", run.Status);
        Assert.Equal(3, run.Attempts);
        Assert.Equal(BotRun.REASON_FAILED, run.Reason);
    }

    [Fact]
    public async Task PauseAsync_ShouldInsertThePausedState_WhenTheUserHasNone()
    {
        // Arrange
        BotState? inserted = null;
        _states.Setup(r => r.InsertAsync(It.IsAny<BotState>())).Callback<BotState>(s => inserted = s);

        // Act
        await _sut.PauseAsync();

        // Assert
        Assert.NotNull(inserted);
        Assert.True(inserted.Paused);
        Assert.NotNull(inserted.PausedAt);
        Assert.Equal(DateTimeKind.Utc, inserted.UpdatedAt.Kind);
    }

    [Fact]
    public async Task PauseAsync_ShouldUpdateTheState_WhenItWasRunning()
    {
        // Arrange
        var state = new BotState { BotStateId = 1, UserId = 5, Paused = false };
        _states.Setup(r => r.GetAsync()).ReturnsAsync(state);

        // Act
        await _sut.PauseAsync();

        // Assert
        Assert.True(state.Paused);
        Assert.NotNull(state.PausedAt);
        _states.Verify(r => r.UpdateAsync(state), Times.Once);
        _states.Verify(r => r.InsertAsync(It.IsAny<BotState>()), Times.Never);
    }

    [Fact]
    public async Task PauseAsync_ShouldChangeNothing_WhenAlreadyPaused()
    {
        // Arrange
        var pausedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        _states.Setup(r => r.GetAsync()).ReturnsAsync(new BotState { Paused = true, PausedAt = pausedAt });

        // Act
        var status = await _sut.PauseAsync();

        // Assert
        Assert.True(status.Paused);
        Assert.Equal(pausedAt, status.PausedAt);
        _states.Verify(r => r.UpdateAsync(It.IsAny<BotState>()), Times.Never);
    }

    [Fact]
    public async Task PauseAsync_ShouldReturnAPausedAtWithMicrosecondPrecision_AndKeepItWhenPausingAgain()
    {
        // Arrange: an in-memory state, as the repository would keep it between requests.
        // Postgres keeps microseconds; a tick-precise PausedAt would come back different after the round trip.
        BotState? stored = null;
        _states.Setup(r => r.GetAsync()).ReturnsAsync(() => stored);
        _states.Setup(r => r.InsertAsync(It.IsAny<BotState>())).Callback<BotState>(s => stored = s);

        // Act
        var paused = await _sut.PauseAsync();
        var pausedAgain = await _sut.PauseAsync();

        // Assert
        Assert.True(paused.Paused);
        Assert.NotNull(paused.PausedAt);
        Assert.Equal(0, paused.PausedAt.Value.Ticks % 10);
        Assert.Equal(paused.PausedAt, pausedAgain.PausedAt);
        _states.Verify(r => r.InsertAsync(It.IsAny<BotState>()), Times.Once);
        _states.Verify(r => r.UpdateAsync(It.IsAny<BotState>()), Times.Never);
    }

    [Fact]
    public async Task PauseAsync_ShouldSetAPausedAtWithMicrosecondPrecision_WhenItWasRunning()
    {
        // Arrange
        var state = new BotState { BotStateId = 1, UserId = 5, Paused = false };
        _states.Setup(r => r.GetAsync()).ReturnsAsync(state);

        // Act
        var status = await _sut.PauseAsync();

        // Assert
        Assert.NotNull(status.PausedAt);
        Assert.Equal(0, status.PausedAt.Value.Ticks % 10);
        Assert.Equal(state.PausedAt, status.PausedAt);
    }

    [Fact]
    public async Task ResumeAsync_ShouldClearThePause()
    {
        // Arrange
        var state = new BotState { Paused = true, PausedAt = DateTime.UtcNow };
        _states.Setup(r => r.GetAsync()).ReturnsAsync(state);

        // Act
        var status = await _sut.ResumeAsync();

        // Assert
        Assert.False(state.Paused);
        Assert.Null(state.PausedAt);
        Assert.False(status.Paused);
        _states.Verify(r => r.UpdateAsync(state), Times.Once);
    }

    [Fact]
    public async Task ResumeAsync_ShouldNotCreateAState_WhenTheUserNeverPaused()
    {
        // Act
        var status = await _sut.ResumeAsync();

        // Assert
        Assert.False(status.Paused);
        _states.Verify(r => r.InsertAsync(It.IsAny<BotState>()), Times.Never);
        _states.Verify(r => r.UpdateAsync(It.IsAny<BotState>()), Times.Never);
    }

    [Fact]
    public async Task PauseAsync_ShouldPropagateTheConflict_WhenAConcurrentRequestSavedFirst()
    {
        // Arrange
        _states.Setup(r => r.InsertAsync(It.IsAny<BotState>())).ThrowsAsync(new ConflictException("busy"));

        // Act
        var exception = await Record.ExceptionAsync(() => _sut.PauseAsync());

        // Assert
        Assert.IsType<ConflictException>(exception);
    }

    [Fact]
    public async Task GetStatusAsync_ShouldShowTheLostAccess_ApartFromTheUsersPause()
    {
        var detected = new DateTime(2026, 12, 28, 17, 42, 10);
        _states.Setup(r => r.GetAsync()).ReturnsAsync(new BotState
        {
            AccessLostAt = detected, AccessLostReason = LinkedInAccess.VerificationRequired
        });

        var status = await _sut.GetStatusAsync();

        Assert.False(status.Paused);
        Assert.Equal("VerificationRequired", status.AccessLost!.Reason);
        Assert.Equal(detected, status.AccessLost.DetectedAt);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ResumeAsync_ShouldClearTheLostAccess_WithOrWithoutAUserPause(bool paused)
    {
        _states.Setup(r => r.GetAsync())
            .ReturnsAsync(new BotState { Paused = paused, AccessLostAt = DateTime.UtcNow, AccessLostReason = LinkedInAccess.SessionExpired });

        await _sut.ResumeAsync();

        _states.Verify(r => r.ClearAccessLostAsync(It.IsAny<DateTime>()), Times.Once);
        _states.Verify(r => r.UpdateAsync(It.IsAny<BotState>()), paused ? Times.Once() : Times.Never());
    }

    [Fact]
    public async Task PauseAsync_ShouldNotTouchTheLostAccess()
    {
        var state = new BotState { AccessLostAt = DateTime.UtcNow, AccessLostReason = LinkedInAccess.SessionExpired };
        _states.Setup(r => r.GetAsync()).ReturnsAsync(state);

        var status = await _sut.PauseAsync();

        Assert.True(status.Paused);
        Assert.NotNull(status.AccessLost);
        _states.Verify(r => r.ClearAccessLostAsync(It.IsAny<DateTime>()), Times.Never);
    }
}
