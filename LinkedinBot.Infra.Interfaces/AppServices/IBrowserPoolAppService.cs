using Microsoft.Playwright;

namespace LinkedinBot.Infra.Interfaces.AppServices;

/// <summary>
/// SaaS cloud bot: a new browser context per run (own cookies, storage and cache, nothing shared between users), at most
/// CloudBrowser:MaxConcurrentContexts per instance. Stuck contexts are closed by a watchdog; a crashed browser is
/// relaunched on the next acquire.
/// </summary>
public interface IBrowserPoolAppService
{
    /// <summary>
    /// Waits for a free slot and opens a new context with the given Playwright storage state (JSON, may be null).
    /// Cancelling <paramref name="cancellationToken"/> after this returns closes the context, which aborts any
    /// pending Playwright call (they do not observe cancellation tokens).
    /// </summary>
    Task<IBrowserSession> AcquireAsync(long userId, string? storageStateJson, CancellationToken cancellationToken);

    /// <summary>Contexts currently open in this instance.</summary>
    int ActiveContexts { get; }
}

/// <summary>An isolated browser context for one run. Dispose to close it and free the slot.</summary>
public interface IBrowserSession : IAsyncDisposable
{
    long UserId { get; }
    IPage Page { get; }

    /// <summary>
    /// Cancelled when the context is closed for any reason (disposed, cancelled, closed by the watchdog, browser crash):
    /// the run must stop instead of recording the remaining jobs as failed.
    /// </summary>
    CancellationToken Closed { get; }

    /// <summary>Current cookies/local storage (Playwright storage state JSON), e.g. to keep a refreshed session.</summary>
    Task<string> ExportStorageStateAsync();
}
