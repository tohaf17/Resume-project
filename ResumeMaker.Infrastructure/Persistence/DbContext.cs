using Microsoft.EntityFrameworkCore;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Infrastructure.Persistence.Configurations;
using System;
using System.Collections.Generic;
using System.Text;

namespace ResumeMaker.Infrastructure.Persistence
{
    public class AppDbContext : Microsoft.EntityFrameworkCore.DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
        {
        }
        public DbSet<User> Users { get; set; }
        public DbSet<RefreshToken> RefreshTokens { get; set; }
        public DbSet<TelegramAuthRequest> TelegramAuthRequests { get; set; }
        public DbSet<StaticPage> StaticPages { get; set; }
        public DbSet<GuestResumeDraft> GuestResumeDrafts { get; set; }
        public DbSet<Resume> Resumes { get; set; }
        public DbSet<ResumeVersion> ResumeVersions { get; set; }
        public DbSet<ResumeTemplate> ResumeTemplates { get; set; }
        public DbSet<RegistrationPromptEvent> RegistrationPromptEvents { get; set; }
        public DbSet<PhotoCleanupOutboxItem> PhotoCleanupOutbox { get; set; }
        public DbSet<AccountDeletionRequest> AccountDeletionRequests => Set<AccountDeletionRequest>();
        public DbSet<ResumePhoto> ResumePhotos { get; set; }
        public DbSet<ExportJob> ExportJobs => Set<ExportJob>();
        public DbSet<TemplateBlobCleanupOutboxItem> TemplateBlobCleanupOutbox => Set<TemplateBlobCleanupOutboxItem>();
        public DbSet<Feature> Features => Set<Feature>();
        public DbSet<TariffPlan> TariffPlans => Set<TariffPlan>();
        public DbSet<TariffPlanFeature> TariffPlanFeatures => Set<TariffPlanFeature>();
        public DbSet<Subscription> Subscriptions => Set<Subscription>();
        public DbSet<Payment> Payments => Set<Payment>();
        public DbSet<PaymentWebhookEvent> PaymentWebhookEvents => Set<PaymentWebhookEvent>();
        public DbSet<ActivityLog> ActivityLogs => Set<ActivityLog>();
        public DbSet<IntegrationConfig> IntegrationConfigs => Set<IntegrationConfig>();
        public DbSet<IntegrationToken> IntegrationTokens => Set<IntegrationToken>();
        public DbSet<OAuthState> OAuthStates => Set<OAuthState>();
        public DbSet<AdminMagicLink> AdminMagicLinks => Set<AdminMagicLink>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.ApplyConfigurationsFromAssembly(typeof(UserConfiguration).Assembly);

            modelBuilder.Entity<Resume>()
                .Property(r => r.UpdatedAt)
                .IsConcurrencyToken();
        }
    }
}
