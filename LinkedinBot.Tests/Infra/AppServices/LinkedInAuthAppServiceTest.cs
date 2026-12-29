using Microsoft.Playwright;
using Moq;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.AppServices;
using LinkedinBot.Tests.Helpers;
using Microsoft.Extensions.Options;

namespace LinkedinBot.Tests.Infra.AppServices;

public class LinkedInAuthAppServiceTest
{
    private const string EMAIL = "someone@example.com";
    private static readonly string PASSWORD = Guid.NewGuid().ToString("N");

    private readonly ListLogger<LinkedInAuthAppService> _logger = new();

    private LinkedInAuthAppService CreateSut(bool credentials = true) =>
        new(Options.Create(new LinkedInSettings
        {
            Email = credentials ? EMAIL : string.Empty,
            Password = credentials ? PASSWORD : string.Empty
        }), _logger)
        {
            LoginFormTimeout = TimeSpan.FromSeconds(1),
            LoginResultTimeout = TimeSpan.FromSeconds(1),
            LoginPollInterval = TimeSpan.FromMilliseconds(50)
        };

    private static string[] Screenshots() =>
        Directory.Exists("debug") ? Directory.GetFiles("debug", "login*") : [];

    [BrowserFact]
    public async Task TryLogInAsync_ShouldConfirm_WhenTheSessionReachesTheFeed()
    {
        await using var linkedIn = await LinkedInLoginPage.OpenAsync();
        await linkedIn.AddCookieAsync("li_at");

        Assert.Equal(LinkedInAccess.Confirmed, await CreateSut().TryLogInAsync(linkedIn.Page, CancellationToken.None));
    }

    [BrowserFact]
    public async Task TryLogInAsync_ShouldReportAnExpiredSession_WithoutCredentials()
    {
        await using var linkedIn = await LinkedInLoginPage.OpenAsync();

        Assert.Equal(LinkedInAccess.SessionExpired,
            await CreateSut(credentials: false).TryLogInAsync(linkedIn.Page, CancellationToken.None));
    }

    [BrowserFact]
    public async Task TryLogInAsync_ShouldLogInWithOneSubmit_DroppingOnlyTheDeadLoginCookie()
    {
        // Arrange: a login cookie the feed no longer receives, and another cookie
        await using var linkedIn = await LinkedInLoginPage.OpenAsync(LinkedInLoginPage.ACCEPT);
        await linkedIn.AddCookieAsync("li_at", "/jobs");
        await linkedIn.AddCookieAsync("bcookie");

        // Act
        var access = await CreateSut().TryLogInAsync(linkedIn.Page, CancellationToken.None);

        // Assert
        Assert.Equal(LinkedInAccess.Confirmed, access);
        Assert.Equal(1, await linkedIn.SubmitsAsync());
        var cookies = await linkedIn.Context.CookiesAsync();
        Assert.Contains(cookies, c => c.Name == "bcookie");
        Assert.DoesNotContain(cookies, c => c.Name == "li_at" && c.Path == "/jobs");
    }

    [BrowserFact]
    public async Task TryLogInAsync_ShouldReportAVerification_WithoutTryingTheCredentials()
    {
        // Arrange: the feed address turns into a checkpoint while loading
        await using var linkedIn = await LinkedInLoginPage.OpenAsync(
            feed: "<script>history.replaceState(null, '', '/checkpoint/challenge/abc')</script>");

        // Act
        var access = await CreateSut().TryLogInAsync(linkedIn.Page, CancellationToken.None);

        // Assert
        Assert.Equal(LinkedInAccess.VerificationRequired, access);
        Assert.EndsWith("/checkpoint/challenge/abc", linkedIn.Page.Url);
    }

    [BrowserFact]
    public async Task TryLogInAsync_ShouldNotReadAVerificationFromThePostsOfTheFeed()
    {
        await using var linkedIn = await LinkedInLoginPage.OpenAsync(feed: "<p>Insira o código de verificação</p>");
        await linkedIn.AddCookieAsync("li_at");

        Assert.Equal(LinkedInAccess.Confirmed, await CreateSut().TryLogInAsync(linkedIn.Page, CancellationToken.None));
    }

    [BrowserTheory]
    [InlineData(LinkedInLoginPage.CHALLENGE, LinkedInAccess.VerificationRequired)]
    [InlineData(LinkedInLoginPage.REFUSE, LinkedInAccess.LoginRefused)]
    [InlineData(LinkedInLoginPage.REFUSE_WITH_A_HIDDEN_COPY_FIRST, LinkedInAccess.LoginRefused)]
    [InlineData(LinkedInLoginPage.NOTHING, LinkedInAccess.Unconfirmed)]
    public async Task TryLogInAsync_ShouldSubmitOnce_AndReadTheAnswer(string onSubmit, LinkedInAccess expected)
    {
        // Arrange
        await using var linkedIn = await LinkedInLoginPage.OpenAsync(onSubmit);
        var before = Screenshots();

        // Act
        var access = await CreateSut().TryLogInAsync(linkedIn.Page, CancellationToken.None);

        // Assert
        Assert.Equal(expected, access);
        Assert.Equal(1, await linkedIn.SubmitsAsync());
        Assert.Equal(before, Screenshots());
        Assert.DoesNotContain(PASSWORD, _logger.Text);
        Assert.DoesNotContain(EMAIL, _logger.Text);
    }

    [BrowserFact]
    public async Task TryLogInAsync_ShouldNotConfirmNorCallItExpired_WhenTheLoginFormDoesNotShowUp()
    {
        await using var linkedIn = await LinkedInLoginPage.OpenAsync(loginForm: false);

        Assert.Equal(LinkedInAccess.Unconfirmed, await CreateSut().TryLogInAsync(linkedIn.Page, CancellationToken.None));
    }

    [BrowserFact]
    public async Task TryLogInAsync_ShouldReportAVerification_WhenTheLoginTurnsIntoAChallengeWithoutAForm()
    {
        // Arrange: only the address tells it is a verification
        await using var linkedIn = await LinkedInLoginPage.OpenAsync(loginForm: false,
            noForm: "<script>history.replaceState(null, '', '/checkpoint/challenge/abc')</script>");

        // Act
        var access = await CreateSut().TryLogInAsync(linkedIn.Page, CancellationToken.None);

        // Assert
        Assert.Equal(LinkedInAccess.VerificationRequired, access);
    }

    [BrowserTheory]
    [InlineData(503, LinkedInAccess.Unconfirmed)]
    [InlineData(429, LinkedInAccess.Unconfirmed)]
    [InlineData(200, LinkedInAccess.LoginRefused)]
    public async Task TryLogInAsync_ShouldCallItRefused_OnlyWhenLinkedInAnsweredTheSubmit(int status, LinkedInAccess expected)
    {
        // Arrange: the submit stays at its own address, without an error text
        await using var linkedIn = await LinkedInLoginPage.OpenAsync(LinkedInLoginPage.SUBMIT, submitStatus: status);

        // Act
        var access = await CreateSut().TryLogInAsync(linkedIn.Page, CancellationToken.None);

        // Assert
        Assert.Equal(expected, access);
        Assert.EndsWith("/checkpoint/lg/login-submit", linkedIn.Page.Url);
        Assert.Equal(1, await linkedIn.SubmitsAsync());
    }

    [BrowserFact]
    public async Task TryLogInAsync_ShouldReadAgain_WhenAReadAfterTheSubmitFailsWithThePageOpen()
    {
        // Arrange
        await using var linkedIn = await LinkedInLoginPage.OpenAsync(LinkedInLoginPage.ACCEPT);
        var page = PageFailingOneRead.Over(linkedIn.Page, out var failing);

        // Act
        var access = await CreateSut().TryLogInAsync(page, CancellationToken.None);

        // Assert
        Assert.True(failing.Failed);
        Assert.Equal(LinkedInAccess.Confirmed, access);
        Assert.Equal(1, await linkedIn.SubmitsAsync());
    }

    [BrowserTheory]
    [InlineData(503, false)]
    [InlineData(429, false)]
    [InlineData(200, true)]
    public async Task TryLogInAsync_ShouldNotCallItALostAccess_WhenLinkedInIsUnavailable(int status, bool offline)
    {
        await using var linkedIn = await LinkedInLoginPage.OpenAsync(feedStatus: status, offline: offline);

        Assert.Equal(LinkedInAccess.Unconfirmed, await CreateSut().TryLogInAsync(linkedIn.Page, CancellationToken.None));
    }

    [Fact]
    public async Task TryLogInAsync_ShouldReportAnExpiredSession_OnARedirectLoop()
    {
        var page = new Mock<IPage>();
        page.Setup(p => p.GotoAsync(It.IsAny<string>(), It.IsAny<PageGotoOptions?>()))
            .ThrowsAsync(new PlaywrightException("net::ERR_TOO_MANY_REDIRECTS"));

        var access = await CreateSut(credentials: false).TryLogInAsync(page.Object, CancellationToken.None);

        Assert.Equal(LinkedInAccess.SessionExpired, access);
    }
}
