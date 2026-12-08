namespace ResumeMaker.Application.Exceptions;

public sealed class IntegrationConflictException(string errorCode, string message) : Exception(message)
{
    public string ErrorCode { get; } = errorCode;
}

public sealed class OAuthStateValidationException(string errorCode, string message) : Exception(message)
{
    public string ErrorCode { get; } = errorCode;
}

public sealed class OAuthInvalidGrantException(string message) : Exception(message);

public sealed class IntegrationUnavailableException(
    string errorCode,
    string message,
    int statusCode = 503,
    int? retryAfterSeconds = null) : Exception(message)
{
    public string ErrorCode { get; } = errorCode;
    public int StatusCode { get; } = statusCode;
    public int? RetryAfterSeconds { get; } = retryAfterSeconds;
}
