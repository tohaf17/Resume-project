namespace ResumeMaker.Domain.Auth;

public class AuthValidationRules
{
    public const int OtpLength = 6;
    public const int MaxOtpAttempts = 5;

    public bool IsValidOtpFormat(string? code)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Length != OtpLength)
            return false;

        return code.All(char.IsDigit);
    }

    public bool IsOtpAttemptsExceeded(int attempts)
    {
        if (attempts < 0)
            throw new ArgumentOutOfRangeException(nameof(attempts), "Attempts count cannot be negative.");

        return attempts >= MaxOtpAttempts;
    }

    public bool IsRefreshTokenActive(DateTime expiresAt, DateTime? revokedAt, DateTime utcNow)
    {
        if (revokedAt.HasValue)
            return false;

        return expiresAt > utcNow;
    }
}