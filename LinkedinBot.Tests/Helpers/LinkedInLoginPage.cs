using Microsoft.Playwright;

namespace LinkedinBot.Tests.Helpers;

/// <summary>
/// A headless Chromium page answering LinkedIn's feed and login from a local imitation, by request interception:
/// nothing leaves the machine.
/// </summary>
public sealed class LinkedInLoginPage : IAsyncDisposable
{
    public const string ACCEPT =
        "document.cookie = 'li_at=new; domain=.linkedin.com; path=/'; location.href = '/feed/';";
    public const string CHALLENGE = "location.href = '/checkpoint/challenge/abc';";
    public const string REFUSE = "document.body.insertAdjacentHTML('beforeend', '<p>Senha incorreta</p>');";
    public const string REFUSE_WITH_A_HIDDEN_COPY_FIRST =
        "document.body.insertAdjacentHTML('beforeend', '<p style=\"display:none\">Senha incorreta</p><p>Senha incorreta</p>');";
    public const string SUBMIT = "location.href = '/checkpoint/lg/login-submit';";
    public const string NOTHING = "";

    private IPlaywright? _playwright;
    private IBrowser? _browser;

    public IBrowserContext Context { get; private set; } = null!;
    public IPage Page { get; private set; } = null!;

    /// <summary>Times the login form was submitted.</summary>
    public async Task<int> SubmitsAsync() => await Page.EvaluateAsync<int>("() => Number(localStorage.getItem('submits'))");

    /// <param name="onSubmit">JavaScript run when the form is submitted.</param>
    /// <param name="submitStatus">Status of the page <see cref="SUBMIT"/> goes to.</param>
    /// <param name="noForm">The login page without the form.</param>
    public static async Task<LinkedInLoginPage> OpenAsync(string onSubmit = NOTHING, string feed = "<p>Feed</p>",
        int feedStatus = 200, bool loginForm = true, bool offline = false,
        int submitStatus = 200, string noForm = "<p>Outra página</p>")
    {
        var result = new LinkedInLoginPage { _playwright = await Playwright.CreateAsync() };
        result._browser = await result._playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
        result.Context = await result._browser.NewContextAsync();
        var form = loginForm
            ? $$"""
              <input id="username" autocomplete="username"><input id="password" type="password" autocomplete="current-password">
              <button type="submit">Entrar</button>
              <script>
                document.querySelector('button').onclick = () => {
                  localStorage.setItem('submits', Number(localStorage.getItem('submits')) + 1);
                  {{onSubmit}}
                };
              </script>
              """
            : noForm;
        await result.Context.RouteAsync("**/*", async route =>
        {
            if (offline)
            {
                await route.AbortAsync();
                return;
            }

            var path = new Uri(route.Request.Url).AbsolutePath;
            var isFeed = path.StartsWith("/feed");
            await route.FulfillAsync(new RouteFulfillOptions
            {
                Status = isFeed ? feedStatus : path == "/checkpoint/lg/login-submit" ? submitStatus : 200,
                ContentType = "text/html; charset=utf-8",
                Body = "<meta charset=\"utf-8\">" + (path.StartsWith("/login") ? form : isFeed ? feed : "<p>page</p>")
            });
        });
        result.Context.SetDefaultTimeout(5000);
        result.Page = await result.Context.NewPageAsync();
        return result;
    }

    public Task AddCookieAsync(string name, string path = "/") =>
        Context.AddCookiesAsync([new Cookie { Name = name, Value = "x", Domain = ".linkedin.com", Path = path }]);

    public async ValueTask DisposeAsync()
    {
        if (_browser is not null)
            await _browser.CloseAsync();
        _playwright?.Dispose();
    }
}
