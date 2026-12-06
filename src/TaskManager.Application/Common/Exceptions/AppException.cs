namespace TaskManager.Application.Common.Exceptions;

/// <summary>
/// Base type for expected, user-facing errors. The global exception handler maps each
/// subclass to an HTTP status code and returns its message to the client.
/// </summary>
public abstract class AppException(string message) : Exception(message);

public sealed class NotFoundException(string resource, object key)
    : AppException($"{resource} '{key}' was not found.");

public sealed class UnauthorizedException(string message = "Authentication is required.")
    : AppException(message);

public sealed class ForbiddenException(string message = "You do not have permission to perform this action.")
    : AppException(message);

public sealed class ConflictException(string message) : AppException(message);

public sealed class ValidationException(IDictionary<string, string[]> errors)
    : AppException("One or more validation errors occurred.")
{
    public IDictionary<string, string[]> Errors { get; } = errors;

    public ValidationException(string field, string error)
        : this(new Dictionary<string, string[]> { [field] = [error] })
    {
    }
}
