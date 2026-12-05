namespace ResumeMaker.Domain.Entities;

public sealed class TariffPlan
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public string Currency { get; set; } = "UAH";
    public int DurationDays { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public byte[]? RowVersion { get; set; }
    public ICollection<TariffPlanFeature> Features { get; set; } = new List<TariffPlanFeature>();
}
