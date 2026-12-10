using System.Text.Json;
using LinkedinBot.Api.Handlers;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Moq;

namespace LinkedinBot.Tests.API.Handlers;

public class GlobalExceptionHandlerTest
{
    private readonly Mock<ILogger<GlobalExceptionHandler>> _loggerMock;
    private readonly GlobalExceptionHandler _sut;

    public GlobalExceptionHandlerTest()
    {
        _loggerMock = new Mock<ILogger<GlobalExceptionHandler>>();
        _sut = new GlobalExceptionHandler(_loggerMock.Object);
    }

    [Fact]
    public async Task TryHandleAsync_ShouldReturnGeneric500WithoutDetails_WhenExceptionIsUnexpected()
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        var exception = new InvalidOperationException("Host=db;Password=secret");

        // Act
        var handled = await _sut.TryHandleAsync(context, exception, CancellationToken.None);

        // Assert
        Assert.True(handled);
        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
        context.Response.Body.Position = 0;
        var body = await new StreamReader(context.Response.Body).ReadToEndAsync();
        Assert.DoesNotContain("secret", body);
        var message = JsonDocument.Parse(body).RootElement.GetProperty("message").GetString();
        Assert.Equal(GlobalExceptionHandler.GENERIC_MESSAGE, message);
    }

    [Fact]
    public async Task TryHandleAsync_ShouldLogError_WhenExceptionIsUnexpected()
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        var exception = new InvalidOperationException("boom");

        // Act
        await _sut.TryHandleAsync(context, exception, CancellationToken.None);

        // Assert
        _loggerMock.Verify(l => l.Log(
            LogLevel.Error,
            It.IsAny<EventId>(),
            It.IsAny<It.IsAnyType>(),
            exception,
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }
}
