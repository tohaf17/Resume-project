using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ResumeMaker.Domain.Entities;

namespace ResumeMaker.Infrastructure.Persistence.Configurations;

public sealed class FeatureConfiguration : IEntityTypeConfiguration<Feature>
{
    public void Configure(EntityTypeBuilder<Feature> builder)
    {
        builder.ToTable("Features");
        builder.HasKey(feature => feature.Id);
        builder.Property(feature => feature.Code).HasMaxLength(64).IsRequired();
        builder.Property(feature => feature.Name).HasMaxLength(150).IsRequired();
        builder.HasIndex(feature => feature.Code).IsUnique();
        builder.HasData(
            new Feature { Id = Guid.Parse("10000000-0000-0000-0000-000000000001"), Code = "EXPORT_DOCX", Name = "Експорт DOCX" },
            new Feature { Id = Guid.Parse("10000000-0000-0000-0000-000000000002"), Code = "COLOR_CUSTOMIZATION", Name = "Налаштування кольорів" },
            new Feature { Id = Guid.Parse("10000000-0000-0000-0000-000000000003"), Code = "PREMIUM_TEMPLATE", Name = "Premium-шаблони" });
    }
}
