namespace ResumeMaker.Domain.Entities;

public sealed class Feature
{
    public Guid Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}
