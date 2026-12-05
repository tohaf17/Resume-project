namespace ResumeMaker.Domain.Limits;

public class ResumeLimitEvaluator
{
    private const double WarningThresholdRatio = 0.8;

    public LimitStatus EvaluateStatus(int usedCount, int maxLimit, bool isUnlimited = false)
    {
        if (usedCount < 0)
            throw new ArgumentOutOfRangeException(nameof(usedCount), "Used count cannot be negative.");

        if (!isUnlimited && maxLimit <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxLimit), "Max limit must be greater than zero.");

        if (isUnlimited)
            return LimitStatus.Unlimited;

        if (usedCount >= maxLimit)
            return LimitStatus.Exceeded;

        double usageRatio = (double)usedCount / maxLimit;
        return usageRatio >= WarningThresholdRatio
            ? LimitStatus.Warning
            : LimitStatus.Available;
    }
}