using LinkedinBot.Api.Controllers;
using LinkedinBot.DTO.Exceptions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace LinkedinBot.Tests.API.Controllers;

public class LinkedinBotControllerBaseTest
{
    /// <summary>Exposes the protected Execute of the base controller.</summary>
    private class TestController : LinkedinBotControllerBase
    {
        public Task<IActionResult> Run(Func<Task<IActionResult>> action) => Execute(action);
    }

    private readonly TestController _sut = new()
    {
        ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
    };

    public static TheoryData<AppException, int> AppExceptions => new()
    {
        { new BadRequestException("bad"), StatusCodes.Status400BadRequest },
        { new UnauthorizedException(), StatusCodes.Status401Unauthorized },
        { new ForbiddenException("forbidden"), StatusCodes.Status403Forbidden },
        { new NotFoundException(), StatusCodes.Status404NotFound },
        { new ConflictException("conflict"), StatusCodes.Status409Conflict },
        { new PayloadTooLargeException("too large"), StatusCodes.Status413PayloadTooLarge },
        { new UnsupportedMediaTypeException("type"), StatusCodes.Status415UnsupportedMediaType },
        { new UnprocessableException("unreadable"), StatusCodes.Status422UnprocessableEntity },
        { new ServiceUnavailableException("ai down"), StatusCodes.Status503ServiceUnavailable }
    };

    [Fact]
    public async Task Execute_ShouldReturnActionResult_WhenActionSucceeds()
    {
        // Arrange
        var expected = new OkObjectResult("ok");

        // Act
        var result = await _sut.Run(() => Task.FromResult<IActionResult>(expected));

        // Assert
        Assert.Same(expected, result);
    }

    [Theory]
    [MemberData(nameof(AppExceptions))]
    public async Task Execute_ShouldMapStatusWithMessage_WhenAppExceptionIsThrown(AppException exception, int expectedStatus)
    {
        // Act
        var result = await _sut.Run(() => throw exception);

        // Assert
        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(expectedStatus, objectResult.StatusCode);
        var message = objectResult.Value!.GetType().GetProperty("message")!.GetValue(objectResult.Value);
        Assert.Equal(exception.Message, message);
    }

    [Fact]
    public async Task Execute_ShouldReturnValidationProblem_WhenValidationExceptionIsThrown()
    {
        // Act
        var result = await _sut.Run(() => throw new ValidationException("Email", "Email is required."));

        // Assert
        var objectResult = Assert.IsAssignableFrom<ObjectResult>(result);
        var problem = Assert.IsType<ValidationProblemDetails>(objectResult.Value);
        Assert.Equal(["Email is required."], problem.Errors["Email"]);
    }

    [Fact]
    public async Task Execute_ShouldNotCatch_WhenExceptionIsUnexpected()
    {
        // Act / Assert: unexpected errors are left to the host exception handler (generic 500).
        await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.Run(() => throw new InvalidOperationException("internal detail")));
    }
}
