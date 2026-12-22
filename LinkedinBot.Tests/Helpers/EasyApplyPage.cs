using Microsoft.Playwright;

namespace LinkedinBot.Tests.Helpers;

/// <summary>
/// A headless Chromium page with a local imitation of the Easy Apply dialog, without any network access.
/// </summary>
public sealed class EasyApplyPage : IAsyncDisposable
{
    private IPlaywright? _playwright;
    private IBrowser? _browser;

    public IPage Page { get; private set; } = null!;

    /// <summary>What the submit button does.</summary>
    public enum Submit { Sends, Refused, ClickFails }

    /// <summary>What happens when the form is dismissed.</summary>
    public enum Discard { Confirmed, DialogStaysOpen, ClosesWithoutAsking }

    public static async Task<EasyApplyPage> OpenAsync(string html)
    {
        var result = new EasyApplyPage { _playwright = await Playwright.CreateAsync() };
        result._browser = await result._playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
        var context = await result._browser.NewContextAsync();
        await context.RouteAsync("**/*", route => route.AbortAsync());
        context.SetDefaultTimeout(3000);
        result.Page = await context.NewPageAsync();
        await result.Page.SetContentAsync(html);
        return result;
    }

    /// <summary>
    /// The job page. Each step is the inner HTML of the form; "next" steps advance with "Avançar" and the last one has
    /// the footer given by <paramref name="ending"/>.
    /// </summary>
    public static Task<EasyApplyPage> JobAsync(
        string[] steps, string ending = "submit", Submit submit = Submit.Sends, Discard discard = Discard.Confirmed)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(steps);
        return OpenAsync($$"""
            <button aria-label="Usar a candidatura simplificada" onclick="openForm()">Candidatura simplificada</button>
            <script>
              window.sent = 0;
              const steps = {{json}}, ending = '{{ending}}', submit = '{{submit}}', discard = '{{discard}}';
              let step = 0, form;
              function openForm() {
                form = document.createElement('dialog');
                form.setAttribute('open', '');
                document.body.appendChild(form);
                draw();
              }
              function draw() {
                const last = step === steps.length - 1;
                let footer = '<button onclick="next()">Avançar</button>';
                if (last && ending === 'submit')
                  footer = '<button onclick="send()"' + (submit === 'ClickFails' ? ' disabled' : '') + '>Enviar candidatura</button>';
                if (last && ending === 'none') footer = '';
                form.innerHTML = '<button aria-label="Dispensar" onclick="dismiss()">x</button>'
                  + '<span>' + (step + 1) + ' de ' + (steps.length + 9) + ' páginas</span>' + steps[step] + footer;
              }
              function next() {
                if (form.querySelector('[aria-invalid="true"]')) return; // like the real form: a refused field blocks the step
                if (step < steps.length - 1) { step++; draw(); }
              }
              function send() {
                if (submit === 'Refused') { form.insertAdjacentHTML('beforeend', '<p>Este campo é obrigatório</p>'); return; }
                window.sent++;
                form.remove();
              }
              function dismiss() {
                if (discard === 'ClosesWithoutAsking') { form.remove(); return; }
                const ask = document.createElement('dialog');
                ask.setAttribute('open', '');
                ask.innerHTML = '<button>Descartar</button>';
                ask.querySelector('button').onclick = () => { ask.remove(); if (discard === 'Confirmed') form.remove(); };
                document.body.appendChild(ask);
              }
            </script>
            """);
    }

    public Task<int> SentAsync() => Page.EvaluateAsync<int>("() => window.sent");

    public async ValueTask DisposeAsync()
    {
        if (_browser is not null)
            await _browser.CloseAsync();
        _playwright?.Dispose();
    }
}
