using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Web;
using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Constants;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging;
using Microsoft.Playwright;

namespace LinkedinBot.Infra.Saas.AppServices;

/// <summary>
/// Reads the external application address without opening the employer's site whenever possible: first from the
/// button's link; otherwise by clicking it with the navigation intercepted in the browser context. When LinkedIn itself
/// redirects to the site, the address is read from the request and the page is closed. The address and the Playwright
/// messages (which can quote it) are never logged.
/// </summary>
public class ExternalApplyUrlAppService : IExternalApplyUrlAppService
{
    private const string ANY_URL = "**/*";
    private const int BUTTON_TIMEOUT_MS = 5000;
    private const int POLL_MS = 200;

    private readonly ILogger<ExternalApplyUrlAppService> _logger;

    /// <summary>Most time spent on one job; tests shorten it.</summary>
    internal TimeSpan Limit { get; set; } = TimeSpan.FromSeconds(15);

    public ExternalApplyUrlAppService(ILogger<ExternalApplyUrlAppService> logger)
    {
        _logger = logger;
    }

    public async Task<string?> GetApplyUrlAsync(IPage page, JobListing job, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(job);
        cancellationToken.ThrowIfCancellationRequested();

        var clock = Stopwatch.StartNew();
        try
        {
            await page.GotoAsync(job.JobUrl, new PageGotoOptions
            {
                WaitUntil = WaitUntilState.DOMContentLoaded,
                Timeout = Remaining(clock)
            }).WaitAsync(cancellationToken);

            var button = page.Locator(Selectors.ExternalApplyByAriaLabel)
                .Or(page.Locator(Selectors.VisibleApplyActions).Filter(new LocatorFilterOptions
                {
                    HasTextRegex = new Regex(Selectors.ExternalApplyTextPattern, RegexOptions.IgnoreCase)
                }))
                .First;
            await button.WaitForAsync(new LocatorWaitForOptions
            {
                State = WaitForSelectorState.Visible,
                Timeout = Math.Min(BUTTON_TIMEOUT_MS, Remaining(clock))
            }).WaitAsync(cancellationToken);

            var href = await button.GetAttributeAsync("href").WaitAsync(cancellationToken);
            return FromLink(page.Url, href) ?? await ClickAndCaptureAsync(page, button, clock, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Could not read the external apply address ({ExceptionType}).", ex.GetType().Name);
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A context closed by the run timeout fails the pending call: report it as the cancellation it is.
            throw new OperationCanceledException("The run was cancelled.", cancellationToken);
        }
    }

    /// <summary>The destination written in the link itself, directly or as LinkedIn's redirect parameter.</summary>
    internal static string? FromLink(string pageUrl, string? href)
    {
        if (string.IsNullOrWhiteSpace(href) || !Uri.TryCreate(pageUrl, UriKind.Absolute, out var baseUri)
            || !Uri.TryCreate(baseUri, href, out var uri))
            return null;

        return ExternalApplyUrl.IsLinkedInHost(uri.Host)
            ? ExternalApplyUrl.Normalize(HttpUtility.ParseQueryString(uri.Query)["url"])
            : ExternalApplyUrl.Normalize(uri.AbsoluteUri);
    }

    private async Task<string?> ClickAndCaptureAsync(IPage page, ILocator button, Stopwatch clock,
        CancellationToken cancellationToken)
    {
        var context = page.Context;
        var pagesBefore = context.Pages.ToHashSet();
        var captured = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

        void OnRequest(object? sender, IRequest request)
        {
            if (ExternalNavigation(request) is { } url)
                captured.TrySetResult(url);
        }

        async Task OnRoute(IRoute route)
        {
            if (ExternalNavigation(route.Request) is { } url)
            {
                captured.TrySetResult(url);
                await route.AbortAsync();
                return;
            }

            await route.FallbackAsync();
        }

        Func<IRoute, Task> handler = OnRoute;
        context.Request += OnRequest;
        try
        {
            await context.RouteAsync(ANY_URL, handler);
            await button.ClickAsync(new LocatorClickOptions { Timeout = Math.Min(BUTTON_TIMEOUT_MS, Remaining(clock)) })
                .WaitAsync(cancellationToken);

            var reminderClicked = false;
            while (!captured.Task.IsCompleted && clock.Elapsed < Limit)
            {
                await Task.WhenAny(captured.Task, Task.Delay(POLL_MS, cancellationToken));
                cancellationToken.ThrowIfCancellationRequested();
                if (!captured.Task.IsCompleted && !reminderClicked)
                    reminderClicked = await TryContinueAsync(page, clock);
            }

            return captured.Task.IsCompleted ? await captured.Task : null;
        }
        finally
        {
            context.Request -= OnRequest;
            await CleanUpAsync(context, handler, pagesBefore);
        }
    }

    /// <summary>The address of a main-frame navigation leaving LinkedIn; null for anything else.</summary>
    private static string? ExternalNavigation(IRequest request)
    {
        if (!request.IsNavigationRequest || ExternalApplyUrl.Normalize(request.Url) is not { } url)
            return null;

        try
        {
            return request.Frame.ParentFrame is null ? url : null;
        }
        catch (PlaywrightException)
        {
            // The first navigation of a new tab has no frame yet: it is the tab's main frame.
            return url;
        }
    }

    /// <summary>LinkedIn's safety reminder before leaving, when it shows up.</summary>
    private static async Task<bool> TryContinueAsync(IPage page, Stopwatch clock)
    {
        try
        {
            var button = page.GetByRole(AriaRole.Button,
                new PageGetByRoleOptions { Name = Selectors.SafetyReminderContinueButtonText }).First;
            if (!await button.IsVisibleAsync())
                return false;

            await button.ClickAsync(new LocatorClickOptions { Timeout = 2000 });
            return true;
        }
        catch (Exception ex) when (ex is PlaywrightException or TimeoutException)
        {
            return false;
        }
    }

    private async Task CleanUpAsync(IBrowserContext context, Func<IRoute, Task> handler, HashSet<IPage> pagesBefore)
    {
        try
        {
            await context.UnrouteAsync(ANY_URL, handler);
            foreach (var opened in context.Pages.Where(p => !pagesBefore.Contains(p)).ToList())
                await opened.CloseAsync();
        }
        catch (PlaywrightException ex)
        {
            _logger.LogDebug("Could not clean up after reading an external address ({ExceptionType}).", ex.GetType().Name);
        }
    }

    /// <summary>Playwright timeout left, never zero (which would mean no timeout).</summary>
    private float Remaining(Stopwatch clock) => (float)Math.Max(1, (Limit - clock.Elapsed).TotalMilliseconds);
}
