using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Constants;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;

namespace LinkedinBot.Infra.AppServices;

public class LinkedInAuthAppService : ILinkedInAuthAppService
{
    private readonly LinkedInSettings _settings;
    private readonly ILogger<LinkedInAuthAppService> _logger;

    public LinkedInAuthAppService(IOptions<LinkedInSettings> settings, ILogger<LinkedInAuthAppService> logger)
    {
        _settings = settings.Value;
        _logger = logger;
    }

    public async Task EnsureLoggedInAsync(IPage page)
    {
        _logger.LogInformation("Checking LinkedIn login status...");

        await page.GotoAsync("https://www.linkedin.com/feed/", new PageGotoOptions
        {
            WaitUntil = WaitUntilState.DOMContentLoaded,
            Timeout = 30000
        });

        if (await IsLoggedInAsync(page))
        {
            _logger.LogInformation("Already logged in to LinkedIn.");
            return;
        }

        _logger.LogInformation("Not logged in. Performing login...");
        await PerformLoginAsync(page);
    }

    private async Task<bool> IsLoggedInAsync(IPage page)
    {
        try
        {
            await page.WaitForURLAsync("**/feed/**", new PageWaitForURLOptions { Timeout = 5000 });
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    private async Task PerformLoginAsync(IPage page)
    {
        try
        {
            await SubmitLoginFormAsync(page);
        }
        catch (Exception ex) when (ex is TimeoutException or PlaywrightException)
        {
            await SaveDebugScreenshotAsync(page, "login-failed");
            throw;
        }

        try
        {
            await page.WaitForURLAsync("**/feed/**", new PageWaitForURLOptions { Timeout = 15000 });
            _logger.LogInformation("Login successful!");
            return;
        }
        catch (TimeoutException)
        {
            await SaveDebugScreenshotAsync(page, "login-verification");
            _logger.LogWarning(
                "Login did not redirect to feed. A security verification may be required. " +
                "Please complete the verification in the browser window. Waiting up to 120 seconds...");
        }

        try
        {
            await page.WaitForURLAsync("**/feed/**", new PageWaitForURLOptions { Timeout = 120000 });
            _logger.LogInformation("Login successful after verification!");
        }
        catch (TimeoutException)
        {
            await SaveDebugScreenshotAsync(page, "login-failed");
            throw new InvalidOperationException(
                "Login failed. Could not reach the LinkedIn feed after 120 seconds. " +
                "Please check credentials or complete any pending verification.");
        }
    }

    private async Task SubmitLoginFormAsync(IPage page)
    {
        await page.GotoAsync("https://www.linkedin.com/login", new PageGotoOptions
        {
            WaitUntil = WaitUntilState.DOMContentLoaded
        });

        // Some login variants do not use autocomplete='username': also match by type/name and by the field label.
        var emailInput = page.Locator(Selectors.LoginEmailInput)
            .Or(page.GetByLabel(Selectors.LoginEmailLabel, new PageGetByLabelOptions { Exact = true })
                .And(page.Locator("input:visible"))) // the form has a hidden copy: keep only the visible field
            .First;
        var passwordInput = page.Locator(Selectors.LoginPasswordInput).First;

        // The new login page is rendered client-side: wait for the form instead of checking it once.
        await passwordInput.WaitForAsync(new LocatorWaitForOptions { Timeout = 20000 });

        if (!await IsVisibleWithinAsync(emailInput, 5000))
        {
            await LogVisibleInputsAsync(page);
            await SaveDebugScreenshotAsync(page, "login-no-email-field");
            throw new InvalidOperationException(
                "Login failed: the e-mail field was not found on the login page. Not submitting the form.");
        }

        if (string.IsNullOrEmpty(await emailInput.InputValueAsync()))
            await emailInput.FillAsync(_settings.Email);
        else
            _logger.LogInformation("Email already pre-filled, skipping username input.");

        if (string.IsNullOrEmpty(await emailInput.InputValueAsync()))
        {
            await SaveDebugScreenshotAsync(page, "login-email-not-filled");
            throw new InvalidOperationException(
                "Login failed: the e-mail field is still empty after filling it. Not submitting the form.");
        }

        await passwordInput.FillAsync(_settings.Password);

        _logger.LogInformation("Credentials entered. Clicking sign in...");

        // The new sign-in button is type='button' with the text inside a <span>: match it by role and name.
        var signInButton = page.Locator(Selectors.LoginSubmitButton)
            .Or(page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = Selectors.LoginSubmitButtonText, Exact = true }))
            .First;
        await signInButton.ClickAsync(new LocatorClickOptions { Timeout = 15000 });
    }

    private static async Task<bool> IsVisibleWithinAsync(ILocator locator, int timeoutMs)
    {
        try
        {
            await locator.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = timeoutMs });
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    private async Task LogVisibleInputsAsync(IPage page)
    {
        try
        {
            // Only field attributes, never values.
            var inputs = await page.Locator("input:visible").EvaluateAllAsync<string[]>(
                "els => els.map(e => `type=${e.type} id=${e.id} name=${e.name} autocomplete=${e.autocomplete} aria-label=${e.getAttribute('aria-label')}`)");
            _logger.LogWarning("Visible inputs on the login page: {Inputs}", string.Join(" | ", inputs));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not list the login page inputs.");
        }
    }

    private async Task SaveDebugScreenshotAsync(IPage page, string name)
    {
        try
        {
            var screenshotPath = Path.GetFullPath(Path.Combine("debug", $"{name}-{DateTime.Now:yyyyMMdd-HHmmss}.png"));
            Directory.CreateDirectory(Path.GetDirectoryName(screenshotPath)!);
            await page.ScreenshotAsync(new PageScreenshotOptions { Path = screenshotPath, FullPage = true });
            _logger.LogWarning("Login screenshot saved: {Screenshot} | URL: {Url}", screenshotPath, page.Url);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not save login screenshot.");
        }
    }
}
