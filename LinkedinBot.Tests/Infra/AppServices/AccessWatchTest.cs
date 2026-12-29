using System.Diagnostics;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Saas.AppServices;
using LinkedinBot.Tests.Helpers;
using Microsoft.Playwright;

namespace LinkedinBot.Tests.Infra.AppServices;

public class AccessWatchTest
{
    private const string JOB_URL = "https://www.linkedin.com/jobs/view/1/";

    /// <summary>LinkedIn imitated by request interception: nothing leaves the machine.</summary>
    private sealed class Browser : IAsyncDisposable
    {
        private IPlaywright _playwright = null!;
        private IBrowser _browser = null!;

        public IBrowserContext Context { get; private set; } = null!;
        public IPage Page { get; private set; } = null!;

        public static async Task<Browser> OpenAsync(string jobHtml, bool loggedIn = true)
        {
            var result = new Browser { _playwright = await Playwright.CreateAsync() };
            result._browser = await result._playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
            result.Context = await result._browser.NewContextAsync();
            await result.Context.RouteAsync("**/*", route => route.FulfillAsync(new RouteFulfillOptions
            {
                ContentType = "text/html",
                Body = route.Request.Url == JOB_URL ? jobHtml : "<p>page</p>"
            }));
            if (loggedIn)
                await result.Context.AddCookiesAsync([new Cookie { Name = "li_at", Value = "x", Domain = ".linkedin.com", Path = "/" }]);
            result.Page = await result.Context.NewPageAsync();
            return result;
        }

        public async ValueTask DisposeAsync()
        {
            await _browser.CloseAsync();
            _playwright.Dispose();
        }
    }

    [BrowserFact]
    public async Task ARedirectToTheLogin_ShouldCloseThePage_AndEndAPendingCall()
    {
        // Arrange
        await using var browser = await Browser.OpenAsync(
            "<script>setTimeout(() => location.href = 'https://www.linkedin.com/login', 300)</script>");
        using var sut = new AccessWatch(browser.Page);
        await browser.Page.GotoAsync(JOB_URL);
        var clock = Stopwatch.StartNew();

        // Act: a call that would otherwise wait 30 s.
        var exception = await Record.ExceptionAsync(() => browser.Page.WaitForSelectorAsync("#never"));

        // Assert
        Assert.NotNull(exception);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10));
        Assert.True(browser.Page.IsClosed);
        Assert.Equal(LinkedInAccess.SessionExpired, await sut.CheckAsync());
    }

    [BrowserFact]
    public async Task ARedirectToACheckpoint_ShouldReportAVerification()
    {
        // Arrange
        await using var browser = await Browser.OpenAsync("");
        using var sut = new AccessWatch(browser.Page);

        // Act
        await Record.ExceptionAsync(() => browser.Page.GotoAsync("https://www.linkedin.com/checkpoint/challenge/abc"));

        // Assert
        Assert.Equal(LinkedInAccess.VerificationRequired, await sut.CheckAsync());
    }

    [BrowserFact]
    public async Task ALoginPageInAnIframe_ShouldBeIgnored()
    {
        // Arrange
        await using var browser = await Browser.OpenAsync("<iframe src='https://www.linkedin.com/login'></iframe>");
        using var sut = new AccessWatch(browser.Page);

        // Act
        await browser.Page.GotoAsync(JOB_URL);

        // Assert
        Assert.Null(await sut.CheckAsync());
        Assert.False(browser.Page.IsClosed);
    }

    [BrowserFact]
    public async Task APublicPageWithoutTheLoginCookie_ShouldReportAnExpiredSession()
    {
        // Arrange
        await using var browser = await Browser.OpenAsync("<p>public job</p>", loggedIn: false);
        using var sut = new AccessWatch(browser.Page);

        // Act
        await browser.Page.GotoAsync(JOB_URL);

        // Assert
        Assert.Equal(LinkedInAccess.SessionExpired, await sut.CheckAsync());
    }

    [BrowserFact]
    public async Task AClosedContext_ShouldNotCountAsALostAccess()
    {
        // Arrange
        await using var browser = await Browser.OpenAsync("");
        using var sut = new AccessWatch(browser.Page);
        await browser.Page.GotoAsync(JOB_URL);

        // Act
        await browser.Context.CloseAsync();

        // Assert
        Assert.Null(await sut.CheckAsync());
    }
}
