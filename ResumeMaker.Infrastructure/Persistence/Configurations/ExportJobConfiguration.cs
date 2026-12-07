using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ResumeMaker.Domain.Entities;

namespace ResumeMaker.Infrastructure.Persistence.Configurations;

public sealed class ExportJobConfiguration : IEntityTypeConfiguration<ExportJob>
{
    public void Configure(EntityTypeBuilder<ExportJob> builder)
    {
        builder.ToTable("ExportJobs");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Format)
            .HasConversion<string>()
            .HasMaxLength(16)
            .IsRequired();

        builder.Property(x => x.Destination)
            .HasConversion<string>()
            .HasMaxLength(24)
            .HasDefaultValue(ResumeMaker.Domain.Enums.ExportDestination.Local)
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(24)
            .IsRequired();

        builder.Property(x => x.SnapshotJson)
            .IsRequired();

        builder.Property(x => x.FileKey)
            .HasMaxLength(500);

        builder.Property(x => x.IdempotencyKey)
            .HasMaxLength(128);

        builder.Property(x => x.DriveFileId)
            .HasMaxLength(256);

        builder.Property(x => x.DriveWebViewLink)
            .HasMaxLength(1000);

        builder.Property(x => x.ErrorCode)
            .HasMaxLength(100);

        builder.Property(x => x.ErrorMessage)
            .HasMaxLength(500);

        builder.HasIndex(x => new { x.ResumeId, x.UserId });
        builder.HasIndex(x => new { x.Status, x.CreatedAt });
        builder.HasIndex(x => new { x.UserId, x.ResumeId, x.Destination, x.IdempotencyKey });

        builder.HasOne(x => x.Resume)
            .WithMany()
            .HasForeignKey(x => x.ResumeId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}