using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ResumeMaker.Domain.Entities;

namespace ResumeMaker.Infrastructure.Persistence.Configurations;

public sealed class ResumeConfiguration : IEntityTypeConfiguration<Resume>
{
    public void Configure(EntityTypeBuilder<Resume> builder)
    {
        builder.ToTable("Resumes");
        builder.HasKey(r => r.Id);

        builder.Property(r => r.Title)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(r => r.Status)
            .IsRequired()
            .HasMaxLength(50);

        builder.HasOne<User>().WithMany().HasForeignKey(r => r.UserId);
        builder.HasOne<ResumeTemplate>().WithMany().HasForeignKey(r => r.TemplateId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
