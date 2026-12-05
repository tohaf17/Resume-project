using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ResumeMaker.Domain.Entities;

namespace ResumeMaker.Infrastructure.Persistence.Configurations;

public sealed class TemplateBlobCleanupOutboxConfiguration : IEntityTypeConfiguration<TemplateBlobCleanupOutboxItem>
{
    public void Configure(EntityTypeBuilder<TemplateBlobCleanupOutboxItem> builder)
    {
        builder.ToTable("TemplateBlobCleanupOutbox");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.LayoutBlobKey).HasMaxLength(500).IsRequired();
        builder.Property(item => item.PreviewBlobKey).HasMaxLength(500).IsRequired();
        builder.HasIndex(item => item.ProcessedAt);
    }
}
