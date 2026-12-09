using Microsoft.Playwright;

namespace LinkedinBot.Infra.Interfaces.AppServices;

public interface IBrowserAppService : IAsyncDisposable
{
    Task InitializeAsync();

    /// <summary>The LinkedIn working tab.</summary>
    Task<IPage> GetPageAsync();

    /// <summary>Opens a URL in a deliberate new tab.</summary>
    Task<IPage> OpenTabAsync(string url);

    /// <summary>
    /// Every open page except the LinkedIn working tab. Read live on every call so a tab the human
    /// closed immediately frees budget.
    /// </summary>
    IReadOnlyList<IPage> GetAssistedTabs();

    /// <summary>Live count of assisted-fill tabs.</summary>
    int CountAssistedTabs();

    /// <summary>
    /// Runs <paramref name="trigger"/> and returns the page the browser opened as a result.
    /// Throws <see cref="TimeoutException"/> if no page appeared.
    /// </summary>
    Task<IPage> CaptureNewTabAsync(Func<Task> trigger, int timeoutMs = 15000);
}
