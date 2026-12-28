using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Saas.AppServices;
using LinkedinBot.Tests.Helpers;
using Microsoft.Extensions.Logging;
using Microsoft.Playwright;
using Moq;

namespace LinkedinBot.Tests.Infra.AppServices;

/// <summary>
/// The LinkedIn job page is imitated by request interception; the "employer" is a local server that counts what it
/// receives. Nothing leaves the machine.
/// </summary>
public sealed class ExternalApplyUrlAppServiceTest : IAsyncLifetime
{
    private const string JOB_URL = "https://www.linkedin.com/jobs/view/1/";
    private const string REDIRECT_URL = "https://www.linkedin.com/redirect";

    private static readonly JobListing JOB = new() { Title = "Dev", JobUrl = JOB_URL, Kind = ApplyKind.External };

    private readonly ConcurrentQueue<string> _employerHits = new();
    private readonly Mock<ILogger<ExternalApplyUrlAppService>> _logger = new();
    private HttpListener? _employer;
    private string _site = "";
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private IPage _page = null!;
    private string _jobHtml = "";

    public async Task InitializeAsync()
    {
        if (new BrowserFactAttribute().Skip is not null)
            return;

        var socket = new TcpListener(IPAddress.Loopback, 0);
        socket.Start();
        var port = ((IPEndPoint)socket.LocalEndpoint).Port;
        socket.Stop();
        _site = $"http://localhost:{port}";
        _employer = new HttpListener();
        _employer.Prefixes.Add(_site + "/");
        _employer.Start();
        _ = ServeAsync(_employer);

        _playwright = await Playwright.CreateAsync();
        _browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
        var context = await _browser.NewContextAsync();
        await context.RouteAsync("**/*", async route =>
        {
            var url = route.Request.Url;
            if (url == JOB_URL)
                await route.FulfillAsync(new RouteFulfillOptions { ContentType = "text/html; charset=utf-8", Body = _jobHtml });
            else if (url == REDIRECT_URL)
                await route.FulfillAsync(new RouteFulfillOptions
                {
                    Status = 302,
                    Headers = new Dictionary<string, string> { ["Location"] = _site + "/redirected" }
                });
            else if (url.StartsWith(_site, StringComparison.Ordinal))
                await route.ContinueAsync();
            else
                await route.AbortAsync();
        });
        _page = await context.NewPageAsync();
    }

    public async Task DisposeAsync()
    {
        if (_browser is not null)
            await _browser.DisposeAsync();
        _playwright?.Dispose();
        _employer?.Close();
    }

    private async Task ServeAsync(HttpListener listener)
    {
        try
        {
            while (listener.IsListening)
            {
                var request = await listener.GetContextAsync();
                var path = request.Request.Url!.AbsolutePath;
                if (path is not ("/favicon.ico" or "/ad"))
                    _employerHits.Enqueue(path);
                var body = Encoding.UTF8.GetBytes("employer");
                await request.Response.OutputStream.WriteAsync(body);
                request.Response.Close();
            }
        }
        catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
        {
            // The test ended.
        }
    }

    private ExternalApplyUrlAppService CreateSut(int limitSeconds = 10) =>
        new(_logger.Object) { Limit = TimeSpan.FromSeconds(limitSeconds) };

    private void Serve(string html) =>
        _jobHtml = $"<meta charset=\"utf-8\"><iframe src=\"{_site}/ad\"></iframe>" + html;

    private void ServeButton(string onClick) =>
        Serve($"<button aria-label=\"Candidatar-se à vaga\" onclick=\"{onClick}\">Candidatar-se</button>");

    private Task<string?> ReadAsync(int limitSeconds = 10, CancellationToken cancellationToken = default) =>
        CreateSut(limitSeconds).GetApplyUrlAsync(_page, JOB, cancellationToken);

    [BrowserFact]
    public async Task ShouldReadTheLink_WithoutClicking()
    {
        Serve($"<a href=\"{_site}/link\" onclick=\"window.clicked = true\">Candidatar-se</a>");

        var url = await ReadAsync();

        Assert.Equal(_site + "/link", url);
        Assert.False(await _page.EvaluateAsync<bool>("() => window.clicked === true"));
        Assert.Empty(_employerHits);
    }

    [BrowserFact]
    public async Task ShouldIgnoreAHiddenCopyOfTheButton()
    {
        Serve($"<button style=\"display:none\">Candidatar-se</button><a href=\"{_site}/link\">Candidatar-se</a>");

        Assert.Equal(_site + "/link", await ReadAsync());
    }

    [BrowserFact]
    public async Task ShouldReadTheRedirectParameterOfTheLink()
    {
        Serve($"<a href=\"/safety/go/?url={Uri.EscapeDataString(_site + "/param?x=1")}\">Candidatar-se</a>");

        Assert.Equal(_site + "/param?x=1", await ReadAsync());
        Assert.Empty(_employerHits);
    }

    [BrowserFact]
    public async Task ShouldCaptureANewTab_WithoutLoadingTheSite_AndCloseIt()
    {
        ServeButton($"window.open('{_site}/tab')");

        var url = await ReadAsync();

        Assert.Equal(_site + "/tab", url);
        Assert.Empty(_employerHits);
        Assert.Single(_page.Context.Pages);
        Assert.Equal(JOB_URL, _page.Url);
    }

    [BrowserFact]
    public async Task ShouldCaptureARedirectFromLinkedIn()
    {
        ServeButton("window.open('/redirect')");

        Assert.Equal(_site + "/redirected", await ReadAsync());
        Assert.Single(_page.Context.Pages);
    }

    [BrowserFact]
    public async Task ShouldCaptureANavigationInTheSameTab_AndKeepThePageUsable()
    {
        ServeButton($"location.href = '{_site}/same'");

        var url = await ReadAsync();

        Assert.Equal(_site + "/same", url);
        Assert.Empty(_employerHits);
        await _page.GotoAsync(JOB_URL);
        Assert.Equal(JOB_URL, _page.Url);
    }

    [BrowserFact]
    public async Task ShouldCaptureABlankTabThatNavigatesLater()
    {
        ServeButton($"const w = window.open('about:blank'); setTimeout(() => w.location = '{_site}/late', 300)");

        Assert.Equal(_site + "/late", await ReadAsync());
        Assert.Empty(_employerHits);
    }

    [BrowserFact]
    public async Task ShouldContinuePastTheSafetyReminder()
    {
        ServeButton("document.body.insertAdjacentHTML('beforeend', " +
            $"'<button onclick=&quot;window.open(\\'{_site}/reminder\\')&quot;>Continuar candidatura</button>')");

        Assert.Equal(_site + "/reminder", await ReadAsync());
    }

    [BrowserFact]
    public async Task ShouldReturnNull_WithoutAnApplyButton()
    {
        Serve("<p>Não está mais aceitando candidaturas</p>");

        Assert.Null(await ReadAsync(limitSeconds: 2));
    }

    [BrowserFact]
    public async Task ShouldReturnNull_WhenNothingLeavesLinkedIn_WithoutLoggingTheAddress()
    {
        ServeButton($"window.hint = '{_site}/never'");

        var url = await ReadAsync(limitSeconds: 2);

        Assert.Null(url);
        Assert.Empty(_employerHits);
        Assert.All(_logger.Invocations, i => Assert.DoesNotContain("linkedin.com", i.Arguments[2].ToString()));
    }

    [BrowserFact]
    public async Task ShouldThrow_WhenTheRunIsCancelled()
    {
        ServeButton("void 0");
        using var cancelled = new CancellationTokenSource(TimeSpan.FromSeconds(1));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ReadAsync(cancellationToken: cancelled.Token));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("/jobs/view/2/")]
    [InlineData("https://lnkd.in/abc")]
    public void FromLink_ShouldIgnoreALinkThatStaysOnLinkedIn(string? href) =>
        Assert.Null(ExternalApplyUrlAppService.FromLink(JOB_URL, href));
}
