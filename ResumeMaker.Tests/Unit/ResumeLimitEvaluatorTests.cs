using ResumeMaker.Domain.Limits;
using ResumeMaker.Tests.Unit.Fixtures;
using Xunit;

namespace ResumeMaker.Tests.Unit;

public class ResumeLimitEvaluatorTests : IClassFixture<DomainTestsFixture>, IDisposable
{
    private readonly DomainTestsFixture _fixture;
    private ResumeLimitEvaluator _evaluator;

    public ResumeLimitEvaluatorTests(DomainTestsFixture fixture)
    {
        _fixture = fixture;
        _evaluator = _fixture.CreateLimitEvaluator();
    }

    public void Dispose()
    {
        _evaluator = null!;
    }

    [Theory]
    [InlineData(0, 10, LimitStatus.Available)]
    [InlineData(7, 10, LimitStatus.Available)]
    [InlineData(8, 10, LimitStatus.Warning)]
    [InlineData(9, 10, LimitStatus.Warning)]
    [InlineData(10, 10, LimitStatus.Exceeded)]
    [InlineData(12, 10, LimitStatus.Exceeded)]
    public void EvaluateStatus_WithVariousUsageValues_ReturnsExpectedStatus(
        int usedCount, int maxLimit, LimitStatus expectedStatus)
    {
        // Arrange
        var evaluator = _evaluator;

        // Act
        var actualStatus = evaluator.EvaluateStatus(usedCount, maxLimit);

        // Assert
        Assert.Equal(expectedStatus, actualStatus);
    }

    [Fact]
    public void EvaluateStatus_WhenPlanIsUnlimited_ReturnsUnlimited()
    {
        // Arrange
        int highUsage = 999;

        // Act
        var result = _evaluator.EvaluateStatus(highUsage, _fixture.DefaultMaxLimit, isUnlimited: true);

        // Assert
        Assert.Equal(LimitStatus.Unlimited, result);
    }

    [Fact]
    public void EvaluateStatus_WhenUsedCountIsNegative_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        int negativeUsedCount = -1;

        // Act
        Action act = () => _evaluator.EvaluateStatus(negativeUsedCount, _fixture.DefaultMaxLimit);

        // Assert
        Assert.Throws<ArgumentOutOfRangeException>(act);
    }

    [Fact]
    public void EvaluateStatus_WhenMaxLimitIsZeroOrNegative_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        int invalidMaxLimit = 0;

        // Act
        Action act = () => _evaluator.EvaluateStatus(usedCount: 0, invalidMaxLimit);

        // Assert
        Assert.Throws<ArgumentOutOfRangeException>(act);
    }
}