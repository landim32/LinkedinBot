using Microsoft.Playwright;

namespace LinkedinBot.Infra.Interfaces.AppServices;

/// <summary>
/// SaaS cloud bot: browser contexts isolated per run (own cookies, storage and cache), limited per worker
/// (CloudBrowser:MaxConcurrentContexts). Stuck contexts are force-closed; a crashed browser is relaunched.
/// </summary>
public interface IBrowserPoolAppService
{
    /// <summary>
    /// Waits for a free slot and opens a new context with the given Playwright storage state (JSON, may be null).
    /// Cancelling <paramref name="cancellationToken"/> after this returns closes the context, which aborts any
    /// pending Playwright call (they do not observe cancellation tokens).
    /// </summary>
    Task<IBrowserSession> AcquireAsync(Guid userId, string? storageStateJson, CancellationToken cancellationToken);

    /// <summary>Contexts currently open in this worker.</summary>
    int ActiveContexts { get; }
}

/// <summary>An isolated browser context for one run. Dispose to close it and free the slot.</summary>
public interface IBrowserSession : IAsyncDisposable
{
    Guid UserId { get; }
    IPage Page { get; }

    /// <summary>Current cookies/local storage (Playwright storage state JSON), e.g. to keep a refreshed session.</summary>
    Task<string> ExportStorageStateAsync();
}
