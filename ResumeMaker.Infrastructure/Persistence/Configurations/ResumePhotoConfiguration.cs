using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ResumeMaker.Domain.Entities;

namespace ResumeMaker.Infrastructure.Persistence.Configurations;

public sealed class ResumePhotoConfiguration : IEntityTypeConfiguration<ResumePhoto>
{
    public void Configure(EntityTypeBuilder<ResumePhoto> builder)
    {
        builder.ToTable("ResumePhotos");
        builder.HasKey(p => p.Id);

        builder.Property(p => p.BlobKey)
            .IsRequired()
            .HasMaxLength(500);

        builder.Property(p => p.ContentType)
            .IsRequired()
            .HasMaxLength(50);

        builder.HasIndex(p => p.ResumeId);

        builder.HasOne(p => p.Resume)
            .WithMany()
            .HasForeignKey(p => p.ResumeId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}