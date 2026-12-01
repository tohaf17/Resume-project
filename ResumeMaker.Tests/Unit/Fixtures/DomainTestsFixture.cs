using ResumeMaker.Domain.Auth;
using ResumeMaker.Domain.Limits;

namespace ResumeMaker.Tests.Unit.Fixtures;

public class DomainTestsFixture : IDisposable
{
    public DateTime BaseUtcNow { get; } = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
    public int DefaultMaxLimit { get; } = 10;
    public string ValidOtpCode { get; } = "482913";

    public AuthValidationRules CreateAuthRules() => new();
    public ResumeLimitEvaluator CreateLimitEvaluator() => new();

    public void Dispose()
    {
        GC.SuppressFinalize(this);
    }
}