using LinkedinBot.Api.Extensions;
using LinkedinBot.DTO.Exceptions;
using Microsoft.AspNetCore.Mvc;

namespace LinkedinBot.Api.Controllers;

/// <summary>
/// Base of the API controllers: runs the action and turns business errors (<see cref="AppException"/>)
/// into HTTP responses with a { message } body (validation errors become a ValidationProblem).
/// Unexpected errors are not caught: they are logged and answered with 500 by the host.
/// </summary>
[ApiController]
public abstract class LinkedinBotControllerBase : ControllerBase
{
    /// <summary>Logged-in user (JWT "sub"); throws UnauthorizedException (401) without one.</summary>
    protected long CurrentUserId => User.GetUserId();

    protected async Task<IActionResult> Execute(Func<Task<IActionResult>> action)
    {
        try
        {
            return await action();
        }
        catch (ValidationException ex)
        {
            return ValidationProblem(new ValidationProblemDetails(ex.Errors.ToDictionary(e => e.Key, e => e.Value)));
        }
        catch (AppException ex)
        {
            return StatusCode(StatusCodeOf(ex), new { message = ex.Message });
        }
    }

    private static int StatusCodeOf(AppException ex) => ex switch
    {
        BadRequestException => StatusCodes.Status400BadRequest,
        UnauthorizedException => StatusCodes.Status401Unauthorized,
        ForbiddenException => StatusCodes.Status403Forbidden,
        NotFoundException => StatusCodes.Status404NotFound,
        ConflictException => StatusCodes.Status409Conflict,
        PayloadTooLargeException => StatusCodes.Status413PayloadTooLarge,
        UnsupportedMediaTypeException => StatusCodes.Status415UnsupportedMediaType,
        UnprocessableException => StatusCodes.Status422UnprocessableEntity,
        ServiceUnavailableException => StatusCodes.Status503ServiceUnavailable,
        _ => StatusCodes.Status400BadRequest
    };
}
