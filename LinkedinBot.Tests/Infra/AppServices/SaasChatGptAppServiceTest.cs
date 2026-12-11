using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Saas.AppServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace LinkedinBot.Tests.Infra.AppServices;

public class SaasChatGptAppServiceTest
{
    [Fact]
    public void ParseCompatibility_ShouldReadTheJson_AlsoInsideAMarkdownFence()
    {
        // Arrange
        const string response = """
            ```json
            {"isCompatible": true, "confidenceScore": 0.8, "reasoning": "ok", "keyMatchingSkills": ["C#"], "missingRequirements": []}
            ```
            """;

        // Act
        var result = SaasChatGptAppService.ParseCompatibility(response, NullLogger.Instance);

        // Assert
        Assert.True(result.IsCompatible);
        Assert.Equal(0.8, result.ConfidenceScore);
        Assert.Equal(["C#"], result.KeyMatchingSkills);
    }

    [Fact]
    public void ParseCompatibility_ShouldReturnAFixedReasoning_AndNeverLogTheResponse_WhenUnreadable()
    {
        // Arrange: the response could quote the resume
        const string response = "{ not json, phone 11999998888";
        var logger = new Mock<ILogger>();
        logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);

        // Act
        var result = SaasChatGptAppService.ParseCompatibility(response, logger.Object);

        // Assert
        Assert.False(result.IsCompatible);
        Assert.Equal(UserJob.REASON_AI_UNREADABLE, result.Reasoning);
        Assert.DoesNotContain("Parse error", result.Reasoning);
        logger.Verify(l => l.Log(LogLevel.Warning, It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((state, _) => !state.ToString()!.Contains("11999998888")),
            null, It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }

    [Fact]
    public async Task AnalyzeJobCompatibilityAsync_ShouldCallTheConfiguredEndpoint_WithTheRunsResume()
    {
        // Arrange: a local OpenAI-compatible provider (e.g. Qwen)
        using var server = new HttpListener();
        var port = FreePort();
        var prefix = $"http://127.0.0.1:{port}/v1/";
        server.Prefixes.Add(prefix);
        server.Start();
        var run = new CloudRunContext();
        run.Configure(new SearchPreference(), "# Resume of the run", null, null, new CloudBrowserSettings());
        var sut = new SaasChatGptAppService(
            Options.Create(new OpenAISettings { ApiKey = "k", Model = "qwen-plus", Endpoint = prefix.TrimEnd('/') }),
            run, NullLogger<SaasChatGptAppService>.Instance);

        // Act
        var call = sut.AnalyzeJobCompatibilityAsync(new JobListing { Title = "Dev" });
        var context = await server.GetContextAsync().WaitAsync(TimeSpan.FromSeconds(10));
        string body;
        using (var reader = new StreamReader(context.Request.InputStream))
            body = await reader.ReadToEndAsync();
        var content = JsonSerializer.Serialize("""{"isCompatible": true, "confidenceScore": 0.7, "reasoning": "ok"}""");
        var response = Encoding.UTF8.GetBytes($$"""
            {"id":"c1","object":"chat.completion","created":1,"model":"qwen-plus",
             "choices":[{"index":0,"message":{"role":"assistant","content":{{content}}},"finish_reason":"stop"}]}
            """);
        context.Response.ContentType = "application/json";
        await context.Response.OutputStream.WriteAsync(response);
        context.Response.Close();
        var result = await call.WaitAsync(TimeSpan.FromSeconds(10));

        // Assert
        Assert.Equal("/v1/chat/completions", context.Request.Url!.AbsolutePath);
        Assert.Contains("# Resume of the run", body);
        Assert.Contains("qwen-plus", body);
        Assert.True(result.IsCompatible);
        Assert.Equal(0.7, result.ConfidenceScore);
    }

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    [Fact]
    public void Constructor_ShouldNotReadTheRunContext_SoItCanBeResolvedBeforeTheRunIsConfigured()
    {
        // Act
        var exception = Record.Exception(() => new SaasChatGptAppService(
            Options.Create(new OpenAISettings { ApiKey = "k" }), new CloudRunContext(), NullLogger<SaasChatGptAppService>.Instance));

        // Assert
        Assert.Null(exception);
    }
}
