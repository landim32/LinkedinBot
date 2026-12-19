using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Saas.AppServices;
using LinkedinBot.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Playwright;
using Moq;

namespace LinkedinBot.Tests.Infra.AppServices;

public class PlaywrightBrowserPoolAppServiceTest : IAsyncLifetime
{
    private readonly CloudBrowserSettings _settings = new() { MaxConcurrentContexts = 2, ActionTimeoutSeconds = 30, MaxContextMinutes = 40 };
    private readonly BrowserSettings _browserSettings = new() { Headless = true, Locale = "pt-BR" };
    private readonly ManualTimeProvider _time = new();
    private readonly List<Mock<IBrowserContext>> _contexts = [];
    private readonly List<BrowserNewContextOptions> _contextOptions = [];
    private Mock<IBrowser> _browser = null!;
    private int _launches;
    private PlaywrightBrowserPoolAppService _sut = null!;

    public Task InitializeAsync()
    {
        _browser = NewBrowser();
        _sut = CreatePool();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _sut.DisposeAsync();

    private PlaywrightBrowserPoolAppService CreatePool() =>
        new(_settings, _browserSettings, NullLogger<PlaywrightBrowserPoolAppService>.Instance,
            () => { _launches++; return Task.FromResult(_browser.Object); }, _time, Timeout.InfiniteTimeSpan);

    private Mock<IBrowser> NewBrowser()
    {
        var browser = new Mock<IBrowser>();
        browser.SetupGet(b => b.IsConnected).Returns(true);
        browser.Setup(b => b.NewContextAsync(It.IsAny<BrowserNewContextOptions>()))
            .ReturnsAsync((BrowserNewContextOptions options) =>
            {
                _contextOptions.Add(options);
                var context = new Mock<IBrowserContext>();
                context.Setup(c => c.NewPageAsync()).ReturnsAsync(Mock.Of<IPage>());
                context.Setup(c => c.CloseAsync(It.IsAny<BrowserContextCloseOptions?>())).Returns(Task.CompletedTask);
                context.Setup(c => c.StorageStateAsync(It.IsAny<BrowserContextStorageStateOptions?>())).ReturnsAsync("{\"cookies\":[]}");
                _contexts.Add(context);
                return context.Object;
            });
        return browser;
    }

    [Fact]
    public async Task AcquireAsync_ShouldOpenANewContextPerRun_WithTheUsersStorageStateAndTimeouts()
    {
        // Act
        await using var first = await _sut.AcquireAsync(5, "{\"cookies\":[1]}", CancellationToken.None);
        await using var second = await _sut.AcquireAsync(6, null, CancellationToken.None);

        // Assert: one browser, two isolated contexts
        Assert.Equal(1, _launches);
        Assert.Equal(2, _contexts.Count);
        Assert.Equal("{\"cookies\":[1]}", _contextOptions[0].StorageState);
        Assert.Null(_contextOptions[1].StorageState);
        Assert.Equal("pt-BR", _contextOptions[0].Locale);
        Assert.Equal(5, first.UserId);
        Assert.Equal(2, _sut.ActiveContexts);
        _contexts[0].Verify(c => c.SetDefaultTimeout(30000f));
        _contexts[0].Verify(c => c.SetDefaultNavigationTimeout(30000f));
    }

    [Fact]
    public async Task DisposeSession_ShouldCloseTheContext_FreeTheSlot_AndSignalClosed()
    {
        // Arrange
        var session = await _sut.AcquireAsync(5, null, CancellationToken.None);

        // Act
        await session.DisposeAsync();

        // Assert
        _contexts[0].Verify(c => c.CloseAsync(It.IsAny<BrowserContextCloseOptions?>()), Times.Once);
        Assert.Equal(0, _sut.ActiveContexts);
        Assert.True(session.Closed.IsCancellationRequested);
    }

    [Fact]
    public async Task AcquireAsync_ShouldWaitForAFreeSlot_WhenAtTheLimit()
    {
        // Arrange
        _settings.MaxConcurrentContexts = 1;
        await _sut.DisposeAsync();
        _sut = CreatePool();
        var first = await _sut.AcquireAsync(5, null, CancellationToken.None);

        // Act
        var waiting = _sut.AcquireAsync(6, null, CancellationToken.None);
        await Task.Delay(50);
        var waitedWhileFull = !waiting.IsCompleted;
        await first.DisposeAsync();
        await using var second = await waiting.WaitAsync(TimeSpan.FromSeconds(5));

        // Assert
        Assert.True(waitedWhileFull);
        Assert.Equal(6, second.UserId);
    }

    [Fact]
    public async Task AcquireAsync_ShouldGiveUpWaiting_WhenCancelled()
    {
        // Arrange
        _settings.MaxConcurrentContexts = 1;
        await _sut.DisposeAsync();
        _sut = CreatePool();
        await using var first = await _sut.AcquireAsync(5, null, CancellationToken.None);
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        // Act
        var exception = await Record.ExceptionAsync(() => _sut.AcquireAsync(6, null, cancel.Token));

        // Assert
        Assert.IsAssignableFrom<OperationCanceledException>(exception);
        Assert.Equal(1, _sut.ActiveContexts);
    }

    [Fact]
    public async Task CancellingTheRun_ShouldCloseItsContext()
    {
        // Arrange
        using var run = new CancellationTokenSource();
        var session = await _sut.AcquireAsync(5, null, run.Token);

        // Act
        run.Cancel();
        await WaitUntilAsync(() => _sut.ActiveContexts == 0);

        // Assert
        _contexts[0].Verify(c => c.CloseAsync(It.IsAny<BrowserContextCloseOptions?>()), Times.Once);
        Assert.True(session.Closed.IsCancellationRequested);
        await session.DisposeAsync(); // idempotent
        _contexts[0].Verify(c => c.CloseAsync(It.IsAny<BrowserContextCloseOptions?>()), Times.Once);
    }

    [Fact]
    public async Task CloseStuckContextsAsync_ShouldCloseOnlyContextsOpenTooLong_AndSignalTheirRuns()
    {
        // Arrange
        var stuck = await _sut.AcquireAsync(5, null, CancellationToken.None);
        _time.Advance(TimeSpan.FromMinutes(30));
        await using var recent = await _sut.AcquireAsync(6, null, CancellationToken.None);
        _time.Advance(TimeSpan.FromMinutes(11)); // stuck: 41 min, recent: 11 min

        // Act
        var closed = await _sut.CloseStuckContextsAsync();

        // Assert
        Assert.Equal(1, closed);
        Assert.True(stuck.Closed.IsCancellationRequested);
        Assert.False(recent.Closed.IsCancellationRequested);
        Assert.Equal(1, _sut.ActiveContexts);
    }

    [Fact]
    public async Task CloseStuckContextsAsync_ShouldNotThrow_WhenClosingFails()
    {
        // Arrange
        await _sut.AcquireAsync(5, null, CancellationToken.None);
        _contexts[0].Setup(c => c.CloseAsync(It.IsAny<BrowserContextCloseOptions?>())).ThrowsAsync(new PlaywrightException("boom"));
        _time.Advance(TimeSpan.FromMinutes(41));

        // Act
        var exception = await Record.ExceptionAsync(() => _sut.CloseStuckContextsAsync());

        // Assert: the slot is freed anyway
        Assert.Null(exception);
        Assert.Equal(0, _sut.ActiveContexts);
    }

    [Fact]
    public async Task ContextClosedFromOutside_ShouldSignalClosed()
    {
        // Arrange
        await using var session = await _sut.AcquireAsync(5, null, CancellationToken.None);

        // Act: e.g. the browser crashed
        _contexts[0].Raise(c => c.Close += null, _contexts[0].Object, _contexts[0].Object);

        // Assert
        Assert.True(session.Closed.IsCancellationRequested);
    }

    [Fact]
    public async Task AcquireAsync_ShouldRelaunchTheBrowser_WhenItDisconnected()
    {
        // Arrange
        await using (await _sut.AcquireAsync(5, null, CancellationToken.None)) { }
        var crashed = _browser;
        crashed.SetupGet(b => b.IsConnected).Returns(false);
        _browser = NewBrowser();

        // Act
        await using var session = await _sut.AcquireAsync(5, null, CancellationToken.None);

        // Assert
        Assert.Equal(2, _launches);
        crashed.Verify(b => b.CloseAsync(It.IsAny<BrowserCloseOptions?>()), Times.Once);
    }

    [Fact]
    public async Task AcquireAsync_ShouldFreeTheSlot_WhenOpeningTheContextFails()
    {
        // Arrange
        _settings.MaxConcurrentContexts = 1;
        await _sut.DisposeAsync();
        _sut = CreatePool();
        _browser.Setup(b => b.NewContextAsync(It.IsAny<BrowserNewContextOptions>())).ThrowsAsync(new PlaywrightException("invalid storage state"));

        // Act
        var exception = await Record.ExceptionAsync(() => _sut.AcquireAsync(5, "{}", CancellationToken.None));

        // Assert: the next run is not blocked
        Assert.IsType<PlaywrightException>(exception);
        Assert.Equal(0, _sut.ActiveContexts);
    }

    [Fact]
    public void Constructor_ShouldThrow_WhenMaxConcurrentContextsIsLessThanOne()
    {
        // Arrange
        _settings.MaxConcurrentContexts = 0;

        // Act
        var exception = Record.Exception(CreatePool);

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
    }

    [Fact]
    public async Task DisposeAsync_ShouldCloseOpenContextsAndTheBrowser()
    {
        // Arrange
        var session = await _sut.AcquireAsync(5, null, CancellationToken.None);

        // Act
        await _sut.DisposeAsync();

        // Assert
        Assert.True(session.Closed.IsCancellationRequested);
        _browser.Verify(b => b.CloseAsync(It.IsAny<BrowserCloseOptions?>()), Times.Once);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => _sut.AcquireAsync(5, null, CancellationToken.None));
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
            await Task.Delay(20);
        Assert.True(condition());
    }
}
