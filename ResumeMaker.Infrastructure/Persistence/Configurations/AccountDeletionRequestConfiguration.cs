using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ResumeMaker.Domain.Entities;

namespace ResumeMaker.Infrastructure.Persistence.Configurations;

public sealed class AccountDeletionRequestConfiguration : IEntityTypeConfiguration<AccountDeletionRequest>
{
    public void Configure(EntityTypeBuilder<AccountDeletionRequest> builder)
    {
        builder.ToTable("AccountDeletionRequests");
        builder.HasKey(request => request.Id);

        builder.Property(request => request.StatusAccessTokenHash)
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(request => request.StatusAccessTokenExpiresAt)
            .IsRequired();

        builder.HasIndex(request => new { request.Status, request.NextAttemptAt });

        builder.Property(request => request.ErrorMessage)
            .HasMaxLength(2000)
            .IsRequired(false);

        builder.HasIndex(request => new { request.Id, request.StatusAccessTokenHash });
        builder.HasIndex(request => new { request.UserId, request.Status });
    }
}
