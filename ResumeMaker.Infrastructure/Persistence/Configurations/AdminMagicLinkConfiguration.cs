using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ResumeMaker.Domain.Entities;

namespace ResumeMaker.Infrastructure.Persistence.Configurations;

public sealed class AdminMagicLinkConfiguration : IEntityTypeConfiguration<AdminMagicLink>
{
    public void Configure(EntityTypeBuilder<AdminMagicLink> builder)
    {
        builder.ToTable("AdminMagicLinks");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.TokenHash)
            .HasMaxLength(64)
            .IsRequired();

        builder.HasIndex(x => x.TokenHash)
            .IsUnique();

        builder.Property(x => x.TelegramUsername)
            .HasMaxLength(100);

        builder.HasIndex(x => x.ExpiresAt);
    }
}
