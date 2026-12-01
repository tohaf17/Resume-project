using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ResumeMaker.Domain.Entities;

namespace ResumeMaker.Infrastructure.Persistence.Configurations;

public sealed class ResumeVersionConfiguration : IEntityTypeConfiguration<ResumeVersion>
{
    public void Configure(EntityTypeBuilder<ResumeVersion> builder)
    {
        builder.HasKey(v => v.Id);

        builder.Property(v => v.Title)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(v => v.ContentJson)
            .IsRequired();

        builder.HasIndex(v => new { v.ResumeId, v.VersionNumber })
            .IsUnique();

        builder.HasOne(v => v.Resume)
            .WithMany()
            .HasForeignKey(v => v.ResumeId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}