using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.AppServices;
using LinkedinBot.Infra.Constants;
using Microsoft.Playwright;

namespace LinkedinBot.Infra.Saas.AppServices;

/// <summary>
/// Watches the run's page after the access was confirmed. A navigation to a login or verification page closes the
/// page, so the pending Playwright calls fail at once instead of waiting for their timeouts.
/// </summary>
internal sealed class AccessWatch : IDisposable
{
    private readonly IPage _page;
    private LinkedInAccess? _lost;

    public AccessWatch(IPage page)
    {
        _page = page;
        _page.FrameNavigated += OnFrameNavigated;
    }

    /// <summary>Why the access was lost, or null. Never throws: a closed context is not a lost access.</summary>
    public async Task<LinkedInAccess?> CheckAsync()
    {
        if (_lost is { } lost)
            return lost;

        try
        {
            if (LostBy(_page.Url) is { } byAddress)
                return byAddress;

            // A public page shows up at the same address without a session.
            var cookies = await _page.Context.CookiesAsync([CloudBotCycleAppService.FEED_URL]);
            return cookies.Any(c => c.Name == Selectors.AuthCookieName) ? null : LinkedInAccess.SessionExpired;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public void Dispose() => _page.FrameNavigated -= OnFrameNavigated;

    private void OnFrameNavigated(object? sender, IFrame frame)
    {
        if (frame != _page.MainFrame || LostBy(frame.Url) is not { } lost)
            return;

        _lost ??= lost;
        // Not awaited: waiting inside the event would block the connection that answers the close.
        _ = CloseQuietlyAsync();
    }

    private async Task CloseQuietlyAsync()
    {
        try { await _page.CloseAsync(); }
        catch (PlaywrightException) { }
    }

    private static LinkedInAccess? LostBy(string url) => LinkedInPageClassifier.Classify(url) switch
    {
        LinkedInPageKind.Login => LinkedInAccess.SessionExpired,
        LinkedInPageKind.Verification => LinkedInAccess.VerificationRequired,
        _ => null
    };
}
