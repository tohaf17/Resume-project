using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ResumeMaker.Domain.Entities;

namespace ResumeMaker.Infrastructure.Persistence.Configurations;

public sealed class PhotoCleanupOutboxConfiguration : IEntityTypeConfiguration<PhotoCleanupOutboxItem>
{
    public void Configure(EntityTypeBuilder<PhotoCleanupOutboxItem> builder)
    {
        builder.HasKey(x => x.Id);

        builder.Property(x => x.PhotoKey)
            .IsRequired()
            .HasMaxLength(500);

        builder.HasIndex(x => x.ProcessedAt);
    }
}