using System.Collections.Concurrent;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;

namespace LinkedinBot.Infra.Saas.AppServices;

/// <summary>
/// One Chromium per CloudWorker instance and one <b>new</b> browser context per run: contexts share no cookies, storage
/// or cache, so each user's browsing is isolated, at a fraction of the memory of a browser per user. A semaphore caps the
/// open contexts (CloudBrowser:MaxConcurrentContexts); a watchdog closes contexts open longer than
/// CloudBrowser:MaxContextMinutes and signals their run (<see cref="IBrowserSession.Closed"/>); a crashed or disconnected
/// browser is relaunched on the next acquire. Singleton.
/// </summary>
public sealed class PlaywrightBrowserPoolAppService : IBrowserPoolAppService, IAsyncDisposable, IDisposable
{
    private static readonly string[] LAUNCH_ARGS = ["--disable-blink-features=AutomationControlled"];
    private const string USER_AGENT =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
    private static readonly TimeSpan WATCHDOG_PERIOD = TimeSpan.FromMinutes(1);

    private readonly CloudBrowserSettings _settings;
    private readonly BrowserSettings _browserSettings;
    private readonly ILogger<PlaywrightBrowserPoolAppService> _logger;
    private readonly Func<Task<IBrowser>> _launchBrowser;
    private readonly TimeProvider _time;
    private readonly SemaphoreSlim _slots;
    private readonly SemaphoreSlim _launchLock = new(1, 1);
    private readonly ConcurrentDictionary<Guid, Session> _active = new();
    private readonly CancellationTokenSource _stopWatchdog = new();
    private readonly Task _watchdog;
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private int _disposed;

    public PlaywrightBrowserPoolAppService(
        IOptions<CloudBrowserSettings> settings,
        IOptions<BrowserSettings> browserSettings,
        ILogger<PlaywrightBrowserPoolAppService> logger)
        : this(settings.Value, browserSettings.Value, logger, null, TimeProvider.System, WATCHDOG_PERIOD)
    {
    }

    /// <summary>For tests: a fake browser launcher, clock and watchdog period (<see cref="Timeout.InfiniteTimeSpan"/> = no watchdog loop).</summary>
    internal PlaywrightBrowserPoolAppService(
        CloudBrowserSettings settings,
        BrowserSettings browserSettings,
        ILogger<PlaywrightBrowserPoolAppService> logger,
        Func<Task<IBrowser>>? launchBrowser,
        TimeProvider time,
        TimeSpan watchdogPeriod)
    {
        if (settings.MaxConcurrentContexts < 1)
            throw new InvalidOperationException("CloudBrowser:MaxConcurrentContexts must be at least 1.");

        _settings = settings;
        _browserSettings = browserSettings;
        _logger = logger;
        _launchBrowser = launchBrowser ?? LaunchAsync;
        _time = time;
        _slots = new SemaphoreSlim(settings.MaxConcurrentContexts, settings.MaxConcurrentContexts);
        _watchdog = watchdogPeriod == Timeout.InfiniteTimeSpan
            ? Task.CompletedTask
            : Task.Run(() => RunWatchdogAsync(watchdogPeriod, _stopWatchdog.Token));
    }

    public int ActiveContexts => _active.Count;

    public async Task<IBrowserSession> AcquireAsync(long userId, string? storageStateJson, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed == 1, this);
        await _slots.WaitAsync(cancellationToken);

        IBrowserContext? context = null;
        try
        {
            var browser = await GetBrowserAsync();
            context = await browser.NewContextAsync(new BrowserNewContextOptions
            {
                StorageState = string.IsNullOrWhiteSpace(storageStateJson) ? null : storageStateJson,
                Locale = _browserSettings.Locale,
                TimezoneId = _settings.TimezoneId,
                ViewportSize = new ViewportSize { Width = 1920, Height = 1080 },
                UserAgent = USER_AGENT
            });
            context.SetDefaultTimeout(_settings.ActionTimeoutSeconds * 1000f);
            context.SetDefaultNavigationTimeout(_settings.ActionTimeoutSeconds * 1000f);
            var page = await context.NewPageAsync();

            var session = new Session(this, context, page, userId, _time.GetUtcNow());
            _active[session.Id] = session;
            session.CloseOnCancel(cancellationToken);
            _logger.LogInformation("Browser context opened for user {UserId} ({Active}/{Max}).",
                userId, _active.Count, _settings.MaxConcurrentContexts);
            return session;
        }
        catch
        {
            if (context is not null)
                await CloseQuietlyAsync(context);
            _slots.Release();
            throw;
        }
    }

    private async Task<IBrowser> LaunchAsync()
    {
        _playwright ??= await Playwright.CreateAsync();
        return await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = _browserSettings.Headless,
            Channel = _browserSettings.Channel,
            ChromiumSandbox = _settings.ChromiumSandbox,
            Args = LAUNCH_ARGS
        });
    }

    private async Task<IBrowser> GetBrowserAsync()
    {
        if (_browser is { IsConnected: true } ready)
            return ready;

        await _launchLock.WaitAsync();
        try
        {
            if (_browser is { IsConnected: true } current)
                return current;

            if (_browser is not null)
            {
                _logger.LogWarning("Browser disconnected (crashed?): relaunching.");
                await CloseQuietlyAsync(_browser);
            }

            _browser = await _launchBrowser();
            _browser.Disconnected += (_, _) =>
            {
                if (_disposed == 0)
                    _logger.LogWarning("Browser disconnected (crashed?): it is relaunched on the next run.");
            };
            _logger.LogInformation("Browser launched (sandbox: {Sandbox}).", _settings.ChromiumSandbox);
            return _browser;
        }
        finally
        {
            _launchLock.Release();
        }
    }

    private async Task RunWatchdogAsync(TimeSpan period, CancellationToken stop)
    {
        using var timer = new PeriodicTimer(period);
        try
        {
            while (await timer.WaitForNextTickAsync(stop))
                await CloseStuckContextsAsync();
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // Pool disposed.
        }
    }

    /// <summary>Closes the contexts open longer than CloudBrowser:MaxContextMinutes. Never throws (watchdog loop).</summary>
    internal async Task<int> CloseStuckContextsAsync()
    {
        var limit = _time.GetUtcNow().AddMinutes(-_settings.MaxContextMinutes);
        var closed = 0;
        foreach (var session in _active.Values.Where(s => s.OpenedAt < limit).ToList())
        {
            try
            {
                _logger.LogWarning("Closing stuck browser context of user {UserId} (open since {OpenedAt:u}).",
                    session.UserId, session.OpenedAt);
                await session.DisposeAsync();
                closed++;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Watchdog could not close the browser context of user {UserId}.", session.UserId);
            }
        }
        return closed;
    }

    private async Task ReleaseAsync(Session session)
    {
        await CloseQuietlyAsync(session.Context);
        if (_active.TryRemove(session.Id, out _))
            _slots.Release();
        _logger.LogInformation("Browser context closed for user {UserId}.", session.UserId);
    }

    private async Task CloseQuietlyAsync(IBrowserContext context)
    {
        try { await context.CloseAsync(); }
        catch (Exception ex) { _logger.LogDebug(ex, "Ignoring error while closing a browser context."); }
    }

    private async Task CloseQuietlyAsync(IBrowser browser)
    {
        try { await browser.CloseAsync(); }
        catch (Exception ex) { _logger.LogDebug(ex, "Ignoring error while closing the browser."); }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
            return;

        _stopWatchdog.Cancel();
        await _watchdog;
        foreach (var session in _active.Values.ToList())
            await session.DisposeAsync();
        if (_browser is not null)
            await CloseQuietlyAsync(_browser);
        _playwright?.Dispose();
        _stopWatchdog.Dispose();
    }

    /// <summary>For containers disposed synchronously; the host disposes asynchronously.</summary>
    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();

    private sealed class Session : IBrowserSession
    {
        private readonly PlaywrightBrowserPoolAppService _pool;
        private readonly CancellationTokenSource _closed = new();
        private CancellationTokenRegistration _cancelRegistration;
        private int _disposed;

        public Session(PlaywrightBrowserPoolAppService pool, IBrowserContext context, IPage page, long userId, DateTimeOffset openedAt)
        {
            _pool = pool;
            Context = context;
            Page = page;
            UserId = userId;
            OpenedAt = openedAt;
            // Closed from outside (browser crash): the run stops instead of failing every remaining job.
            context.Close += (_, _) => SignalClosed();
        }

        public Guid Id { get; } = Guid.NewGuid();
        public DateTimeOffset OpenedAt { get; }
        public IBrowserContext Context { get; }
        public long UserId { get; }
        public IPage Page { get; }
        public CancellationToken Closed => _closed.Token;

        public void CloseOnCancel(CancellationToken cancellationToken) =>
            _cancelRegistration = cancellationToken.Register(() => _ = DisposeAsync().AsTask());

        public Task<string> ExportStorageStateAsync() => Context.StorageStateAsync();

        private void SignalClosed()
        {
            try { _closed.Cancel(); }
            catch (ObjectDisposedException) { }
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 1)
                return;
            // Signal first: a run whose context is being closed (watchdog) sees Closed before its Playwright call fails.
            SignalClosed();
            _cancelRegistration.Unregister(); // never waits (safe when called from the cancel callback)
            await _pool.ReleaseAsync(this);
        }
    }
}
