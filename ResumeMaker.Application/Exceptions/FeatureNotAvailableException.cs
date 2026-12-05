namespace ResumeMaker.Application.Exceptions;

public sealed class FeatureNotAvailableException(string featureCode)
    : Exception($"Feature '{featureCode}' is not available for the current subscription.")
{
    public string FeatureCode { get; } = featureCode;
}
