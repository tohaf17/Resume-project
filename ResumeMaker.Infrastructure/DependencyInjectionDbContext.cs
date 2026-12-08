using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Application.Interfaces.Repositories;
using ResumeMaker.Infrastructure.Persistence;
using ResumeMaker.Infrastructure.Repositories;
using ResumeMaker.Infrastructure.Services;
using ResumeMaker.Infrastructure.BackgroundServices;
using System;
using System.Collections.Generic;
using System.Text;

namespace ResumeMaker.Infrastructure
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddInfrastructure(
            this IServiceCollection services,
            IConfiguration configuration)
        {
            var connectionString = ConnectionStringNormalizer.Normalize(
                configuration.GetConnectionString("DefaultConnection"));

            services.AddDbContext<AppDbContext>(options =>
                options.UseNpgsql(connectionString));

            services.AddDataProtection();
            services.AddSingleton(TimeProvider.System);
            services.AddSingleton<ITokenProtector, DataProtectionTokenProtector>();
            services.AddSingleton<IPasswordHasher, BcryptPasswordHasher>();
            services.AddSingleton<IBlobStorageService, LocalPrivateBlobStorageService>();
            services.AddSingleton<ITelegramMessageSender, TelegramMessageSender>();
            services.AddScoped<IUserRepository, UserRepository>();
            services.AddScoped<ITelegramAuthRepository, TelegramAuthRepository>();
            services.AddScoped<IAdminAuthService, AdminAuthService>();
            services.AddScoped<ITelegramAuthService, TelegramAuthService>();
            services.AddScoped<ILandingService, LandingService>();
            services.AddScoped<IJwtTokenGenerator, JwtTokenGenerator>();
            services.AddScoped<IGuestResumeService, GuestResumeService>();
            services.AddHostedService<TelegramBotWorker>();
            services.AddSingleton<IResumeExportQueue, ChannelResumeExportQueue>();
            services.AddScoped<IResumeExportService, ResumeExportService>();
            services.AddHostedService<ResumeExportWorker>();
            services.AddHostedService<TemplateBlobCleanupBackgroundService>();
            services.AddSingleton<IResumeDocumentGenerator, PdfResumeDocumentGenerator>();
            services.AddScoped<IResumeDocumentGenerator, DocxResumeGenerator>();
            services.AddScoped<IStaticPageService, StaticPageService>();
            services.AddScoped<ITemplateService, TemplateService>();
            services.AddScoped<IAdminTemplateService, AdminTemplateService>();
            services.AddScoped<IRegistrationPromptAnalyticsService, RegistrationPromptAnalyticsService>();
            services.AddScoped<IPhotoCleanupService, PhotoCleanupService>();
            services.AddSingleton<HttpClient>();
            services.AddScoped<ITariffPlanService, TariffPlanService>();
            services.AddScoped<IEntitlementService, EntitlementService>();
            services.AddScoped<IPaymentProvider, StripePaymentProvider>();
            services.AddScoped<IPaymentService, PaymentService>();
            services.AddScoped<IActivityLogService, ActivityLogService>();
            services.AddHostedService<SubscriptionExpirationBackgroundService>();
            services.AddHttpClient<IOAuthProviderClient, HttpOAuthProviderClient>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(15);
            });
            services.AddScoped<IOAuthIntegrationService, OAuthIntegrationService>();
            services.AddScoped<ILinkedInImportService, LinkedInImportService>();
            services.AddScoped<IAccountProfileService, AccountProfileService>();
            return services;
        }
    }
}
