using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ResumeMaker.Domain.Entities;

namespace ResumeMaker.Infrastructure.Persistence.Configurations;

public sealed class IntegrationConfigConfiguration : IEntityTypeConfiguration<IntegrationConfig>
{
    public void Configure(EntityTypeBuilder<IntegrationConfig> builder)
    {
        builder.ToTable("IntegrationConfigs");
        builder.HasKey(x => x.Provider);

        builder.Property(x => x.Provider)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.ClientId)
            .HasMaxLength(256)
            .IsRequired();

        builder.Property(x => x.ClientSecretReference)
            .HasMaxLength(256)
            .IsRequired();

        builder.Property(x => x.AllowedScopes)
            .HasMaxLength(1000)
            .IsRequired();

        builder.Property(x => x.Status)
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.LastErrorCode)
            .HasMaxLength(100);
    }
}
