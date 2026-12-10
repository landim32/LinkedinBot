using Microsoft.AspNetCore.Diagnostics;

namespace LinkedinBot.Api.Handlers;

/// <summary>
/// Single place that answers unexpected errors (anything the controllers did not turn into an HTTP status):
/// logs the exception at Error and returns 500 with a generic { message }, never the exception details.
/// </summary>
public class GlobalExceptionHandler : IExceptionHandler
{
    public const string GENERIC_MESSAGE = "An unexpected error occurred.";

    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger)
    {
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        _logger.LogError(exception, "Unhandled error on {Method} {Path}", httpContext.Request.Method, httpContext.Request.Path);

        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await httpContext.Response.WriteAsJsonAsync(new { message = GENERIC_MESSAGE }, cancellationToken);
        return true;
    }
}
