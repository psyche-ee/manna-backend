namespace manna_backend.Exceptions;

public class ApiException : Exception
{
    public int StatusCode { get; }
    public string Title { get; }

    public ApiException(int statusCode, string title, string message) : base(message)
    {
        StatusCode = statusCode;
        Title = title;
    }
}

public class ValidationFailedException : ApiException
{
    public ValidationFailedException(string message) : base(400, "Validation failed", message)
    {
    }
}

public class UnauthorizedException : ApiException
{
    public UnauthorizedException(string message = "Authentication is required.") : base(401, "Unauthorized", message)
    {
    }
}

public class ForbiddenException : ApiException
{
    public ForbiddenException(string message = "You do not have permission to perform this action.") : base(403, "Forbidden", message)
    {
    }
}

public class NotFoundException : ApiException
{
    public NotFoundException(string message = "The requested resource was not found.") : base(404, "Not found", message)
    {
    }
}

public class ConflictException : ApiException
{
    public ConflictException(string message) : base(409, "Conflict", message)
    {
    }
}
