using System.Collections.Concurrent;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;

namespace LinkedinBot.Infra.Saas.AppServices;

/// <summary>
/// One Chromium per worker process and one <b>new</b> browser context per run: contexts share no cookies,
/// storage or cache, so users are isolated, and they are much lighter than a browser per user.
/// A semaphore caps open contexts (memory); a watchdog force-closes contexts open longer than
/// CloudBrowser:MaxContextMinutes; a crashed/disconnected browser is relaunched on the next acquire.
/// Singleton.
/// </summary>
public sealed class PlaywrightBrowserPoolAppService : IBrowserPoolAppService, IAsyncDisposable
{
    private static readonly string[] LaunchArgs = ["--disable-blink-features=AutomationControlled", "--no-sandbox"];
    private const string UserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    private readonly CloudBrowserSettings _settings;
    private readonly ILogger<PlaywrightBrowserPoolAppService> _logger;
    private readonly SemaphoreSlim _slots;
    private readonly SemaphoreSlim _launchLock = new(1, 1);
    private readonly ConcurrentDictionary<Guid, Session> _active = new();
    private readonly Timer _watchdog;
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private bool _disposed;

    public PlaywrightBrowserPoolAppService(IOptions<CloudBrowserSettings> settings, ILogger<PlaywrightBrowserPoolAppService> logger)
        : this(settings, logger, TimeSpan.FromMinutes(1)) { }

    /// <summary>For tests: a shorter watchdog period.</summary>
    public PlaywrightBrowserPoolAppService(
        IOptions<CloudBrowserSettings> settings, ILogger<PlaywrightBrowserPoolAppService> logger, TimeSpan watchdogPeriod)
    {
        _settings = settings.Value;
        _logger = logger;
        if (_settings.MaxConcurrentContexts < 1)
            throw new InvalidOperationException("CloudBrowser:MaxConcurrentContexts must be >= 1.");
        _slots = new SemaphoreSlim(_settings.MaxConcurrentContexts, _settings.MaxConcurrentContexts);
        _watchdog = new Timer(_ => _ = CloseStuckContextsAsync(), null, watchdogPeriod, watchdogPeriod);
    }

    public int ActiveContexts => _active.Count;

    public async Task<IBrowserSession> AcquireAsync(Guid userId, string? storageStateJson, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        await _slots.WaitAsync(cancellationToken);

        IBrowserContext? context = null;
        try
        {
            var browser = await GetBrowserAsync();
            context = await browser.NewContextAsync(new BrowserNewContextOptions
            {
                StorageState = string.IsNullOrWhiteSpace(storageStateJson) ? null : storageStateJson,
                Locale = _settings.Locale,
                TimezoneId = _settings.TimezoneId,
                ViewportSize = new ViewportSize { Width = 1920, Height = 1080 },
                UserAgent = UserAgent
            });
            context.SetDefaultTimeout(_settings.ActionTimeoutSeconds * 1000f);
            context.SetDefaultNavigationTimeout(_settings.ActionTimeoutSeconds * 1000f);
            var page = await context.NewPageAsync();

            var session = new Session(this, context, page, userId);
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

            _playwright ??= await Playwright.CreateAsync();
            _browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
            {
                Headless = _settings.Headless,
                Channel = _settings.Channel,
                Args = LaunchArgs
            });
            _browser.Disconnected += (_, _) => _logger.LogWarning("Browser disconnected.");
            _logger.LogInformation("Browser launched ({Channel}, headless: {Headless}).", _settings.Channel, _settings.Headless);
            return _browser;
        }
        finally
        {
            _launchLock.Release();
        }
    }

    private async Task CloseStuckContextsAsync()
    {
        var limit = DateTime.UtcNow.AddMinutes(-_settings.MaxContextMinutes);
        foreach (var session in _active.Values.Where(s => s.OpenedAt < limit))
        {
            _logger.LogWarning("Closing stuck browser context of user {UserId} (open since {OpenedAt:u}).",
                session.UserId, session.OpenedAt);
            await session.DisposeAsync();
        }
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
        if (_disposed)
            return;
        _disposed = true;
        await _watchdog.DisposeAsync();
        foreach (var session in _active.Values)
            await session.DisposeAsync();
        if (_browser is not null)
            await CloseQuietlyAsync(_browser);
        _playwright?.Dispose();
    }

    private sealed class Session : IBrowserSession
    {
        private readonly PlaywrightBrowserPoolAppService _pool;
        private CancellationTokenRegistration _cancelRegistration;
        private int _disposed;

        public Session(PlaywrightBrowserPoolAppService pool, IBrowserContext context, IPage page, Guid userId)
        {
            _pool = pool;
            Context = context;
            Page = page;
            UserId = userId;
        }

        public Guid Id { get; } = Guid.NewGuid();
        public DateTime OpenedAt { get; } = DateTime.UtcNow;
        public IBrowserContext Context { get; }
        public Guid UserId { get; }
        public IPage Page { get; }

        public void CloseOnCancel(CancellationToken cancellationToken) =>
            _cancelRegistration = cancellationToken.Register(() => _ = DisposeAsync().AsTask());

        public Task<string> ExportStorageStateAsync() => Context.StorageStateAsync();

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 1)
                return;
            _cancelRegistration.Unregister(); // never waits (safe when called from the cancel callback)
            await _pool.ReleaseAsync(this);
        }
    }
}
