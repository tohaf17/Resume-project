using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ResumeMaker.Domain.Entities;

namespace ResumeMaker.Infrastructure.Persistence.Configurations;

public sealed class IntegrationTokenConfiguration : IEntityTypeConfiguration<IntegrationToken>
{
    public void Configure(EntityTypeBuilder<IntegrationToken> builder)
    {
        builder.ToTable("IntegrationTokens");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Provider)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.Scope)
            .HasMaxLength(1000)
            .IsRequired();

        builder.Property(x => x.AccessTokenEncrypted)
            .HasMaxLength(4000)
            .IsRequired();

        builder.Property(x => x.RefreshTokenEncrypted)
            .HasMaxLength(4000);

        builder.Property(x => x.SubjectId)
            .HasMaxLength(256)
            .IsRequired();

        builder.Property(x => x.Status)
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.ConcurrencyToken)
            .IsConcurrencyToken();

        builder.HasIndex(x => new { x.Provider, x.UserId, x.Status });
        builder.HasIndex(x => new { x.Provider, x.ConnectedByAdminId, x.Status });
    }
}
