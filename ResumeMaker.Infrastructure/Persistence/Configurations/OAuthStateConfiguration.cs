using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ResumeMaker.Domain.Entities;

namespace ResumeMaker.Infrastructure.Persistence.Configurations;

public sealed class OAuthStateConfiguration : IEntityTypeConfiguration<OAuthState>
{
    public void Configure(EntityTypeBuilder<OAuthState> builder)
    {
        builder.ToTable("OAuthStates");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.StateHash)
            .HasMaxLength(64)
            .IsRequired();

        builder.HasIndex(x => x.StateHash)
            .IsUnique();

        builder.Property(x => x.ActorRole)
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.Provider)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.SessionBindingHash)
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(x => x.PkceVerifierEncrypted)
            .HasMaxLength(2000)
            .IsRequired();

        builder.Property(x => x.RedirectPath)
            .HasMaxLength(500)
            .IsRequired();

        builder.HasIndex(x => new { x.ExpiresAt, x.ConsumedAt });
    }
}
