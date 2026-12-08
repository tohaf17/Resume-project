using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Domain.Enums;
using ResumeMaker.Infrastructure.Persistence;

namespace ResumeMaker.Infrastructure.BackgroundServices
{
    public class AccountDeletionBackgroundService : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<AccountDeletionBackgroundService> _logger;
        private const int MaxAttempts = 3;

        public AccountDeletionBackgroundService(
            IServiceScopeFactory scopeFactory,
            ILogger<AccountDeletionBackgroundService> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await ProcessPendingDeletionsAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Помилка під час фонового видалення акаунтів.");
                }

                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }

        private async Task ProcessPendingDeletionsAsync(CancellationToken cancellationToken)
        {
            using var scope = _scopeFactory.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var pendingRequests = await dbContext.AccountDeletionRequests
                .Where(r =>
                    r.Status == AccountDeletionStatus.DeletionScheduled ||
                    (r.Status == AccountDeletionStatus.Failed &&
                     (r.NextAttemptAt == null || r.NextAttemptAt <= DateTime.UtcNow)) ||
                    (r.Status == AccountDeletionStatus.InProgress &&
                     r.NextAttemptAt != null && r.NextAttemptAt <= DateTime.UtcNow))
                .OrderBy(r => r.RequestedAt)
                .Take(10)
                .ToListAsync(cancellationToken);

            foreach (var request in pendingRequests)
            {
                request.Status = AccountDeletionStatus.InProgress;
                request.AttemptCount += 1;
                request.NextAttemptAt = DateTime.UtcNow.AddMinutes(5);
                await dbContext.SaveChangesAsync(cancellationToken);

                try
                {
                    await using var tx = await dbContext.Database.BeginTransactionAsync(cancellationToken);

                    var resumes = await dbContext.Resumes
                        .Where(r => r.UserId == request.UserId)
                        .ToListAsync(cancellationToken);

                    var resumeIds = resumes.Select(r => r.Id).ToList();

                    // Видаляємо завдання експорту (ExportJobs), пов'язані з користувачем або його резюме
                    var exportJobs = await dbContext.ExportJobs
                        .Where(e => e.UserId == request.UserId || resumeIds.Contains(e.ResumeId))
                        .ToListAsync(cancellationToken);

                    var blobKeys = resumes
                        .SelectMany(resume => dbContext.ResumePhotos
                            .Where(photo => photo.ResumeId == resume.Id)
                            .Select(photo => photo.BlobKey))
                        .Concat(exportJobs.Select(job => job.FileKey))
                        .Where(key => !string.IsNullOrWhiteSpace(key))
                        .Select(key => key!)
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    var blobStorage = scope.ServiceProvider.GetRequiredService<IBlobStorageService>();
                    foreach (var blobKey in blobKeys)
                        await blobStorage.DeleteAsync(blobKey, cancellationToken);

                    if (exportJobs.Count > 0)
                    {
                        dbContext.ExportJobs.RemoveRange(exportJobs);
                        await dbContext.SaveChangesAsync(cancellationToken);
                    }

                    // Очищаємо версії, фото та самі резюме
                    if (resumes.Count > 0)
                    {
                        // Розриваємо циклічні зовнішні ключі на опубліковану версію та поточне фото
                        foreach (var resume in resumes)
                        {
                            resume.PublishedVersionId = null;
                            resume.CurrentPhotoId = null;
                            resume.UpdatedAt = DateTime.UtcNow;
                        }
                        await dbContext.SaveChangesAsync(cancellationToken);

                        // Видаляємо версії резюме (до фото, бо версія може посилатися на PhotoId)
                        var versions = await dbContext.ResumeVersions
                            .Where(v => resumeIds.Contains(v.ResumeId))
                            .ToListAsync(cancellationToken);
                        if (versions.Count > 0)
                        {
                            dbContext.ResumeVersions.RemoveRange(versions);
                            await dbContext.SaveChangesAsync(cancellationToken);
                        }

                        // Видаляємо фотографії резюме
                        var photos = await dbContext.ResumePhotos
                            .Where(p => resumeIds.Contains(p.ResumeId))
                            .ToListAsync(cancellationToken);
                        if (photos.Count > 0)
                        {
                            dbContext.ResumePhotos.RemoveRange(photos);
                            await dbContext.SaveChangesAsync(cancellationToken);
                        }

                        // Видаляємо самі резюме
                        dbContext.Resumes.RemoveRange(resumes);
                        await dbContext.SaveChangesAsync(cancellationToken);
                    }

                    // Видаляємо всі refresh-токени користувача
                    var refreshTokens = await dbContext.RefreshTokens
                        .Where(t => t.UserId == request.UserId)
                        .ToListAsync(cancellationToken);
                    if (refreshTokens.Count > 0)
                    {
                        dbContext.RefreshTokens.RemoveRange(refreshTokens);
                    }

                    // Видаляємо OAuth-токени та незавершені OAuth-стани користувача
                    var integrationTokens = await dbContext.IntegrationTokens
                        .Where(t => t.UserId == request.UserId)
                        .ToListAsync(cancellationToken);
                    if (integrationTokens.Count > 0)
                    {
                        dbContext.IntegrationTokens.RemoveRange(integrationTokens);
                    }

                    var oauthStates = await dbContext.OAuthStates
                        .Where(s => s.ActorId == request.UserId && s.ActorRole == "User")
                        .ToListAsync(cancellationToken);
                    if (oauthStates.Count > 0)
                    {
                        dbContext.OAuthStates.RemoveRange(oauthStates);
                    }

                    // Видаляємо локальні payment/subscription записи разом із персональним акаунтом
                    var paymentIds = await dbContext.Payments
                        .Where(payment => payment.UserId == request.UserId)
                        .Select(payment => payment.Id)
                        .ToListAsync(cancellationToken);
                    if (paymentIds.Count > 0)
                    {
                        var webhookEvents = await dbContext.PaymentWebhookEvents
                            .Where(paymentEvent => paymentEvent.PaymentId.HasValue && paymentIds.Contains(paymentEvent.PaymentId.Value))
                            .ToListAsync(cancellationToken);
                        dbContext.PaymentWebhookEvents.RemoveRange(webhookEvents);
                        var payments = await dbContext.Payments
                            .Where(payment => paymentIds.Contains(payment.Id))
                            .ToListAsync(cancellationToken);
                        dbContext.Payments.RemoveRange(payments);
                    }

                    var subscriptions = await dbContext.Subscriptions
                        .Where(subscription => subscription.UserId == request.UserId)
                        .ToListAsync(cancellationToken);
                    dbContext.Subscriptions.RemoveRange(subscriptions);

                    await dbContext.ActivityLogs
                        .Where(log => log.UserId == request.UserId)
                        .ExecuteDeleteAsync(cancellationToken);

                    // Видаляємо заявки Telegram (якщо TelegramUserId заповнений) та самого користувача
                    var user = await dbContext.Users
                        .FirstOrDefaultAsync(u => u.Id == request.UserId, cancellationToken);

                    if (user is not null)
                    {
                        if (user.TelegramUserId is { } telegramId && telegramId != 0)
                        {
                            var authRequests = await dbContext.TelegramAuthRequests
                                .Where(a => a.TelegramChatId == telegramId)
                                .ToListAsync(cancellationToken);
                            if (authRequests.Count > 0)
                            {
                                dbContext.TelegramAuthRequests.RemoveRange(authRequests);
                            }
                        }

                        dbContext.Users.Remove(user);
                    }

                    request.Status = AccountDeletionStatus.Completed;
                    request.CompletedAt = DateTime.UtcNow;
                    request.NextAttemptAt = null;

                    await dbContext.SaveChangesAsync(cancellationToken);
                    await tx.CommitAsync(cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Спроба видалення акаунта {RequestId} завершилася помилкою.", request.Id);
                    dbContext.ChangeTracker.Clear();

                    var failedRequest = await dbContext.AccountDeletionRequests
                        .FirstOrDefaultAsync(r => r.Id == request.Id, cancellationToken);

                    if (failedRequest is not null)
                    {
                        failedRequest.Status = AccountDeletionStatus.Failed;
                        failedRequest.ErrorMessage = "ACCOUNT_DELETION_RETRYABLE_FAILURE";
                        var retryDelaySeconds = Math.Min(300, Math.Pow(2, Math.Min(failedRequest.AttemptCount, 8)) * 5);
                        failedRequest.NextAttemptAt = DateTime.UtcNow.AddSeconds(retryDelaySeconds);
                        await dbContext.SaveChangesAsync(cancellationToken);
                    }
                }
            }
        }
    }
}
