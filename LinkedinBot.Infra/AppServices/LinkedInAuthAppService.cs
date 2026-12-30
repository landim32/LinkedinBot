using System.Text.RegularExpressions;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Constants;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;

namespace LinkedinBot.Infra.AppServices;

public class LinkedInAuthAppService : ILinkedInAuthAppService
{
    private const string FEED_URL = "https://www.linkedin.com/feed/";

    private readonly LinkedInSettings _settings;
    private readonly ILogger<LinkedInAuthAppService> _logger;

    public LinkedInAuthAppService(IOptions<LinkedInSettings> settings, ILogger<LinkedInAuthAppService> logger)
    {
        _settings = settings.Value;
        _logger = logger;
    }

    /// <summary>Cloud login: how long to wait for the form, for the answer after submitting, and between checks.</summary>
    internal TimeSpan LoginFormTimeout { get; set; } = TimeSpan.FromSeconds(20);

    internal TimeSpan LoginResultTimeout { get; set; } = TimeSpan.FromSeconds(15);

    internal TimeSpan LoginPollInterval { get; set; } = TimeSpan.FromMilliseconds(500);

    public async Task<LinkedInAccess> TryLogInAsync(IPage page, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var expired = false;
            try
            {
                var response = await page.GotoAsync(FEED_URL, new PageGotoOptions
                {
                    WaitUntil = WaitUntilState.DOMContentLoaded,
                    Timeout = 30000
                }).WaitAsync(cancellationToken);
                if (IsUnavailable(response))
                    return LinkedInAccess.Unconfirmed;
            }
            catch (PlaywrightException ex) when (IsRedirectLoop(ex))
            {
                // A login cookie LinkedIn no longer accepts can bounce between the feed and the login.
                expired = true;
            }

            if (!expired)
            {
                var kind = LinkedInPageClassifier.Classify(page.Url);
                var hasCookie = await HasAuthCookieAsync(page);
                if (kind == LinkedInPageKind.Feed && hasCookie)
                    return LinkedInAccess.Confirmed;
                if (kind == LinkedInPageKind.Verification || kind != LinkedInPageKind.Feed && await IsVerificationPageAsync(page))
                    return LinkedInAccess.VerificationRequired;
                if (kind == LinkedInPageKind.Other && hasCookie)
                    return LinkedInAccess.Unconfirmed;
            }

            if (string.IsNullOrEmpty(_settings.Email) || string.IsNullOrEmpty(_settings.Password))
                return LinkedInAccess.SessionExpired;

            cancellationToken.ThrowIfCancellationRequested();
            return await SubmitOnceAsync(page, cancellationToken);
        }
        catch (Exception ex) when (ex is TimeoutException or PlaywrightException && !cancellationToken.IsCancellationRequested)
        {
            // Only the type: a Playwright message can quote what was typed in the form.
            _logger.LogWarning("Could not confirm the LinkedIn access ({ExceptionType}).", ex.GetType().Name);
            return LinkedInAccess.Unconfirmed;
        }
    }

    /// <summary>One submit of the stored credentials, never repeated; a verification is never solved.</summary>
    private async Task<LinkedInAccess> SubmitOnceAsync(IPage page, CancellationToken cancellationToken)
    {
        // Only the dead login cookie: the others identify the browser LinkedIn already knows.
        await page.Context.ClearCookiesAsync(new BrowserContextClearCookiesOptions { Name = Selectors.AuthCookieName });

        // Whether the last page LinkedIn answered with was a 429/5xx: that is not a refused login.
        var unavailable = false;
        void OnResponse(object? sender, IResponse response)
        {
            // IsNavigationRequest first: the frame of other requests (e.g. a service worker) may not be readable.
            if (response.Request.IsNavigationRequest && response.Frame == page.MainFrame)
                unavailable = IsUnavailable(response);
        }

        page.Response += OnResponse;
        try
        {
            try
            {
                await SubmitLoginFormAsync(page, quiet: true).WaitAsync(cancellationToken);
            }
            catch (InvalidOperationException)
            {
                // No form: a verification page or a slow one, never proof that the session expired.
                return LinkedInPageClassifier.Classify(page.Url) == LinkedInPageKind.Verification || await IsVerificationPageAsync(page)
                    ? LinkedInAccess.VerificationRequired
                    : LinkedInAccess.Unconfirmed;
            }

            // The form has a hidden copy: only the visible error counts.
            var error = page.GetByText(new Regex(Selectors.LoginErrorTextPattern, RegexOptions.IgnoreCase))
                .And(page.Locator(Selectors.VisibleElement))
                .First;
            var deadline = DateTime.UtcNow + LoginResultTimeout;
            while (true)
            {
                try
                {
                    if (await ReadLoginResultAsync(page, error) is { } result)
                        return result;
                }
                catch (PlaywrightException) when (!page.IsClosed)
                {
                    // The page navigated during the read ("Execution context was destroyed"): read it again.
                }

                if (DateTime.UtcNow >= deadline)
                    break;
                await Task.Delay(LoginPollInterval, cancellationToken);
            }

            return !unavailable
                && Uri.TryCreate(page.Url, UriKind.Absolute, out var uri)
                && uri.AbsolutePath.StartsWith(Selectors.LoginSubmitPath, StringComparison.OrdinalIgnoreCase)
                    ? LinkedInAccess.LoginRefused
                    : LinkedInAccess.Unconfirmed;
        }
        finally
        {
            page.Response -= OnResponse;
        }
    }

    /// <summary>What the page says about the submitted login right now; null = nothing yet.</summary>
    private static async Task<LinkedInAccess?> ReadLoginResultAsync(IPage page, ILocator error)
    {
        var kind = LinkedInPageClassifier.Classify(page.Url);
        if (kind == LinkedInPageKind.Feed)
            return await HasAuthCookieAsync(page) ? LinkedInAccess.Confirmed : null;
        if (kind == LinkedInPageKind.Verification)
            return LinkedInAccess.VerificationRequired;
        if (await error.IsVisibleAsync())
            return LinkedInAccess.LoginRefused;
        return await IsVerificationPageAsync(page) ? LinkedInAccess.VerificationRequired : null;
    }

    private static async Task<bool> HasAuthCookieAsync(IPage page)
    {
        var cookies = await page.Context.CookiesAsync([FEED_URL]);
        return cookies.Any(c => c.Name == Selectors.AuthCookieName);
    }

    private static bool IsUnavailable(IResponse? response) => response is { Status: 429 or >= 500 };

    private static bool IsRedirectLoop(PlaywrightException ex) =>
        ex.Message.Contains("ERR_TOO_MANY_REDIRECTS", StringComparison.Ordinal)
        || ex.Message.Contains("NS_ERROR_REDIRECT_LOOP", StringComparison.Ordinal);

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
        }

        if (_settings.VerificationCodeFromConsole && await IsVerificationPageAsync(page))
        {
            await CompleteVerificationFromConsoleAsync(page);
            return;
        }

        _logger.LogWarning(
            "Login did not redirect to feed. A security verification may be required. " +
            "Please complete the verification in the browser window. Waiting up to 120 seconds...");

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

    private static async Task<bool> IsVerificationPageAsync(IPage page)
    {
        var text = page.GetByText(new System.Text.RegularExpressions.Regex(Selectors.VerificationPagePattern,
            System.Text.RegularExpressions.RegexOptions.IgnoreCase));
        return await text.CountAsync() > 0;
    }

    /// <summary>
    /// Asks for the e-mail verification code on the console (e.g. "docker attach linkedinbot-worker"),
    /// types it like a person and waits for the feed. A wrong code asks again until the timeout.
    /// </summary>
    private async Task CompleteVerificationFromConsoleAsync(IPage page)
    {
        var deadline = DateTime.UtcNow.AddMinutes(Math.Max(1, _settings.VerificationCodeTimeoutMinutes));
        var hint = (await page.Locator(Selectors.PageBody).InnerTextAsync()).Contains('@')
            ? " (check the e-mail of your LinkedIn account)" : "";

        _logger.LogWarning(
            "LinkedIn asked for an e-mail verification code{Hint}. Type it in the container terminal: " +
            "docker attach linkedinbot-worker  (detach with Ctrl+P, Ctrl+Q; Ctrl+C stops the bot). " +
            "Waiting up to {Minutes} min.", hint, _settings.VerificationCodeTimeoutMinutes);

        while (DateTime.UtcNow < deadline)
        {
            ConsoleLineReader.Prompt("\nCódigo de verificação do LinkedIn: ");
            var line = await ConsoleLineReader.ReadLineAsync(deadline - DateTime.UtcNow);

            if (line is null)
            {
                if (ConsoleLineReader.InputClosed)
                    throw new InvalidOperationException(
                        "Login failed: LinkedIn asked for a verification code but the console input is not available " +
                        "(in Docker, the worker needs stdin_open: true and tty: true).");
                break; // timeout
            }

            var code = new string(line.Where(char.IsDigit).ToArray());
            if (code.Length < 4)
            {
                ConsoleLineReader.Tell("Código inválido: digite só os números do e-mail.");
                continue;
            }

            var input = page.Locator(Selectors.VerificationCodeInput).First;
            await input.FillAsync(string.Empty);
            await input.PressSequentiallyAsync(code, new LocatorPressSequentiallyOptions { Delay = 150 });

            // The page usually submits by itself when the code is complete; otherwise press Enter once.
            try
            {
                await page.WaitForURLAsync(url => !url.Contains("/login") && !url.Contains("/checkpoint"),
                    new PageWaitForURLOptions { Timeout = 8000 });
            }
            catch (TimeoutException)
            {
                await input.PressAsync("Enter");
            }

            try
            {
                await page.WaitForURLAsync("**/feed/**", new PageWaitForURLOptions { Timeout = 30000 });
                ConsoleLineReader.Tell("Código aceito. Login concluído.");
                _logger.LogInformation("Login successful after e-mail verification code.");
                return;
            }
            catch (TimeoutException)
            {
                await SaveDebugScreenshotAsync(page, "login-code-rejected");
                if (!await IsVerificationPageAsync(page))
                    throw new InvalidOperationException(
                        $"Login failed after the verification code. Current page: {LogSafe.UrlWithoutQuery(page.Url)}");

                ConsoleLineReader.Tell("O LinkedIn não aceitou o código. Confira o e-mail mais recente e digite de novo.");
                _logger.LogWarning("Verification code was not accepted. Asking again.");
            }
        }

        await SaveDebugScreenshotAsync(page, "login-failed");
        throw new InvalidOperationException(
            $"Login failed: no valid verification code within {_settings.VerificationCodeTimeoutMinutes} minutes.");
    }

    /// <param name="quiet">
    /// Cloud login: no screenshots (the page belongs to the user), a 429/5xx answer is a <see cref="PlaywrightException"/>
    /// and a form that never shows up is an <see cref="InvalidOperationException"/>.
    /// </param>
    private async Task SubmitLoginFormAsync(IPage page, bool quiet = false)
    {
        var response = await page.GotoAsync("https://www.linkedin.com/login", new PageGotoOptions
        {
            WaitUntil = WaitUntilState.DOMContentLoaded
        });
        if (quiet && IsUnavailable(response))
            throw new PlaywrightException("LinkedIn is unavailable.");

        // Some login variants do not use autocomplete='username': also match by type/name and by the field label.
        var emailInput = page.Locator(Selectors.LoginEmailInput)
            .Or(page.GetByLabel(Selectors.LoginEmailLabel, new PageGetByLabelOptions { Exact = true })
                .And(page.Locator(Selectors.VisibleInput))) // the form has a hidden copy: keep only the visible field
            .First;
        var passwordInput = page.Locator(Selectors.LoginPasswordInput).First;

        // The new login page is rendered client-side: wait for the form instead of checking it once.
        try
        {
            await passwordInput.WaitForAsync(new LocatorWaitForOptions { Timeout = (float)LoginFormTimeout.TotalMilliseconds });
        }
        catch (TimeoutException) when (quiet)
        {
            throw new InvalidOperationException("Login failed: the login form did not show up.");
        }

        if (!await IsVisibleWithinAsync(emailInput, quiet ? (int)LoginFormTimeout.TotalMilliseconds : 5000))
        {
            await LogVisibleInputsAsync(page);
            if (!quiet)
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
            if (!quiet)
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
            var inputs = await page.Locator(Selectors.VisibleInput).EvaluateAllAsync<string[]>(
                "els => els.map(e => `type=${e.type} id=${e.id} name=${e.name} autocomplete=${e.autocomplete} aria-label=${e.getAttribute('aria-label')}`)");
            _logger.LogWarning("Visible inputs on the login page: {Inputs}", string.Join(" | ", inputs));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(LogSafe.Of(ex), "Could not list the login page inputs.");
        }
    }

    private async Task SaveDebugScreenshotAsync(IPage page, string name)
    {
        try
        {
            var screenshotPath = Path.GetFullPath(Path.Combine("debug", $"{name}-{DateTime.Now:yyyyMMdd-HHmmss}.png"));
            Directory.CreateDirectory(Path.GetDirectoryName(screenshotPath)!);
            await page.ScreenshotAsync(new PageScreenshotOptions { Path = screenshotPath, FullPage = true });
            _logger.LogWarning("Login screenshot saved: {Screenshot} | URL: {Url}", screenshotPath, LogSafe.UrlWithoutQuery(page.Url));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(LogSafe.Of(ex), "Could not save login screenshot.");
        }
    }
}
