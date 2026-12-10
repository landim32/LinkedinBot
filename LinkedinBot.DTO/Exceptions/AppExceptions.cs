namespace LinkedinBot.DTO.Exceptions;

// Business errors thrown by the SaaS services (LinkedinBot.Domain.Saas). The API turns each type into an
// HTTP status with a { message } body (validation errors become a ValidationProblem).

/// <summary>Base class of the SaaS business errors. The message is safe to show to the client.</summary>
public abstract class AppException : Exception
{
    protected AppException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>Invalid input. <see cref="Errors"/> maps each field to its messages (400).</summary>
public class ValidationException : AppException
{
    public IReadOnlyDictionary<string, string[]> Errors { get; }

    public ValidationException(IDictionary<string, string[]> errors)
        : base("One or more validation errors occurred.")
    {
        Errors = new Dictionary<string, string[]>(errors);
    }

    public ValidationException(string field, string message)
        : this(new Dictionary<string, string[]> { [field] = [message] }) { }
}

/// <summary>Bad request with a single message (400), e.g. invalid or expired link.</summary>
public class BadRequestException : AppException
{
    public BadRequestException(string message) : base(message) { }
}

/// <summary>Not authenticated or invalid credentials/token (401). Keep messages generic.</summary>
public class UnauthorizedException : AppException
{
    public UnauthorizedException(string message = "Invalid token.") : base(message) { }
}

/// <summary>Authenticated but not allowed (403).</summary>
public class ForbiddenException : AppException
{
    public ForbiddenException(string message) : base(message) { }
}

/// <summary>Resource not found for the current user (404).</summary>
public class NotFoundException : AppException
{
    public NotFoundException(string message = "Not found.") : base(message) { }
}

/// <summary>Conflict with the current state, e.g. a limit was reached (409).</summary>
public class ConflictException : AppException
{
    public ConflictException(string message) : base(message) { }
}

/// <summary>Uploaded content too large (413).</summary>
public class PayloadTooLargeException : AppException
{
    public PayloadTooLargeException(string message) : base(message) { }
}

/// <summary>Uploaded content of a type that is not accepted (415).</summary>
public class UnsupportedMediaTypeException : AppException
{
    public UnsupportedMediaTypeException(string message) : base(message) { }
}

/// <summary>Well-formed request whose content cannot be processed (422), e.g. unreadable PDF.</summary>
public class UnprocessableException : AppException
{
    public UnprocessableException(string message) : base(message) { }
}

/// <summary>An external dependency (e.g. the AI) is unavailable now (503).</summary>
public class ServiceUnavailableException : AppException
{
    public ServiceUnavailableException(string message, Exception? inner = null) : base(message, inner) { }
}
