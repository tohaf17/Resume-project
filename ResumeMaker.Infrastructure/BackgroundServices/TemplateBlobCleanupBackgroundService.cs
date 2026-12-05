using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Infrastructure.Persistence;

namespace ResumeMaker.Infrastructure.BackgroundServices;

public sealed class TemplateBlobCleanupBackgroundService(
    IServiceScopeFactory scopeFactory,
    ILogger<TemplateBlobCleanupBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessPendingAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Помилка cleanup шаблонів.");
            }

            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        }
    }

    private async Task ProcessPendingAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var blobStorage = scope.ServiceProvider.GetRequiredService<IBlobStorageService>();
        var jobs = await dbContext.TemplateBlobCleanupOutbox
            .Where(item => item.ProcessedAt == null)
            .OrderBy(item => item.CreatedAt)
            .Take(20)
            .ToListAsync(cancellationToken);

        foreach (var job in jobs)
        {
            try
            {
                job.AttemptCount += 1;
                if (!string.IsNullOrWhiteSpace(job.LayoutBlobKey))
                    await blobStorage.DeleteAsync(job.LayoutBlobKey, cancellationToken);
                if (!string.IsNullOrWhiteSpace(job.PreviewBlobKey))
                    await blobStorage.DeleteAsync(job.PreviewBlobKey, cancellationToken);
                job.ProcessedAt = DateTime.UtcNow;
                await dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Спроба cleanup шаблону {TemplateId} завершилася помилкою.", job.TemplateId);
                dbContext.ChangeTracker.Clear();
            }
        }
    }
}
