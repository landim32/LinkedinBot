using Microsoft.Playwright;

namespace LinkedinBot.Tests.Helpers;

/// <summary>A test that needs the Playwright Chromium: skipped, not failed, when it is not installed.</summary>
public sealed class BrowserFactAttribute : FactAttribute
{
    private static readonly Lazy<bool> INSTALLED = new(IsChromiumInstalled);

    public BrowserFactAttribute()
    {
        if (!INSTALLED.Value)
            Skip = "Playwright Chromium is not installed: run 'playwright install chromium' to validate the browser flow.";
    }

    private static bool IsChromiumInstalled()
    {
        using var playwright = Playwright.CreateAsync().GetAwaiter().GetResult();
        return File.Exists(playwright.Chromium.ExecutablePath);
    }
}

/// <summary>Same as <see cref="BrowserFactAttribute"/>, for theories.</summary>
public sealed class BrowserTheoryAttribute : TheoryAttribute
{
    public BrowserTheoryAttribute() => Skip = new BrowserFactAttribute().Skip;
}
