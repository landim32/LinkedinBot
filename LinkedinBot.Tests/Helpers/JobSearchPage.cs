using System.Text.Json;
using Microsoft.Playwright;

namespace LinkedinBot.Tests.Helpers;

/// <summary>A job of the fake search: its id and the HTML of the apply area of its detail panel.</summary>
public record FakeJob(string Id, string ActionsHtml);

/// <summary>
/// A headless Chromium page answering the LinkedIn job search from a local imitation (cards, detail panel and
/// pagination), by request interception: nothing leaves the machine.
/// </summary>
public sealed class JobSearchPage : IAsyncDisposable
{
    public const string EASY_APPLY = "<button class=\"jobs-apply-button\">Candidatura simplificada</button>";
    public const string EXTERNAL = "<a class=\"jobs-apply-button\" href=\"https://employer.example/apply\">Candidatar-se</a>";
    public const string CLASS_ONLY = "<button class=\"jobs-apply-button\">Ver mais</button>";
    public const string DRAFT = "<button class=\"jobs-apply-button\">Continuar</button>";
    public const string CLOSED = "<p>Não está mais aceitando candidaturas</p>";

    private IPlaywright? _playwright;
    private IBrowser? _browser;

    public IPage Page { get; private set; } = null!;

    /// <summary>Addresses of the searches opened.</summary>
    public List<string> Searches { get; } = [];

    /// <summary>Ids of the cards clicked, in order.</summary>
    public async Task<string[]> ClickedAsync() => await Page.EvaluateAsync<string[]>("() => window.clicked");

    /// <summary>Ids of the jobs dismissed, in order.</summary>
    public async Task<string[]> DismissedAsync() => await Page.EvaluateAsync<string[]>("() => window.dismissed");

    /// <param name="pages">The jobs of each results page.</param>
    public static async Task<JobSearchPage> OpenAsync(params FakeJob[][] pages)
    {
        var result = new JobSearchPage { _playwright = await Playwright.CreateAsync() };
        result._browser = await result._playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
        var context = await result._browser.NewContextAsync();
        var html = Html(pages);
        await context.RouteAsync("**/*", async route =>
        {
            if (!route.Request.Url.StartsWith("https://www.linkedin.com/jobs/search/", StringComparison.Ordinal))
            {
                await route.AbortAsync();
                return;
            }

            result.Searches.Add(route.Request.Url);
            await route.FulfillAsync(new RouteFulfillOptions { ContentType = "text/html; charset=utf-8", Body = html });
        });
        context.SetDefaultTimeout(5000);
        result.Page = await context.NewPageAsync();
        return result;
    }

    private static string Html(FakeJob[][] pages) => $$"""
        <meta charset="utf-8">
        <div id="list"></div>
        <div id="pages"></div>
        <div data-sdui-screen="com.linkedin.SemanticJobDetails" id="panel"></div>
        <script>
          window.clicked = [];
          window.dismissed = [];
          const pages = {{JsonSerializer.Serialize(pages)}};
          function show(index) {
            const list = document.getElementById('list');
            list.innerHTML = '';
            for (const job of pages[index]) {
              const card = document.createElement('div');
              card.setAttribute('role', 'button');
              card.setAttribute('componentkey', 'job-card-component-ref-' + job.Id);
              card.textContent = 'Vaga ' + job.Id;
              card.onclick = () => {
                window.clicked.push(job.Id);
                document.getElementById('panel').innerHTML =
                  '<p><a href="/jobs/view/' + job.Id + '/">Vaga ' + job.Id + '</a></p>'
                  + '<a aria-label="Empresa ACME" href="#">ACME</a><p>Remoto · há 1 dia</p>'
                  + '<div data-testid="expandable-text-box">Descrição</div>' + job.ActionsHtml;
              };
              const dismiss = document.createElement('button');
              dismiss.setAttribute('aria-label', 'Fechar vaga de Vaga ' + job.Id);
              dismiss.textContent = 'x';
              dismiss.onclick = event => { event.stopPropagation(); window.dismissed.push(job.Id); };
              card.appendChild(dismiss);
              list.appendChild(card);
            }
            const nav = document.getElementById('pages');
            nav.innerHTML = '';
            if (index + 1 < pages.length) {
              const next = document.createElement('button');
              next.setAttribute('aria-label', 'Página ' + (index + 2));
              next.textContent = String(index + 2);
              next.onclick = () => show(index + 1);
              nav.appendChild(next);
            }
          }
          show(0);
        </script>
        """;

    public async ValueTask DisposeAsync()
    {
        if (_browser is not null)
            await _browser.DisposeAsync();
        _playwright?.Dispose();
    }
}
