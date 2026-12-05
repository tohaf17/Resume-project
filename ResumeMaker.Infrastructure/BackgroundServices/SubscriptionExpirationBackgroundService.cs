using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ResumeMaker.Domain.Enums;
using ResumeMaker.Infrastructure.Persistence;

namespace ResumeMaker.Infrastructure.BackgroundServices;

public sealed class SubscriptionExpirationBackgroundService(
    IServiceScopeFactory scopeFactory,
    ILogger<SubscriptionExpirationBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var now = DateTime.UtcNow;
                var expired = await dbContext.Subscriptions
                    .Where(subscription => subscription.Status == SubscriptionStatus.Active && subscription.ExpiresAt <= now)
                    .ToListAsync(stoppingToken);

                if (expired.Count > 0)
                {
                    var userIds = expired.Select(subscription => subscription.UserId).Distinct().ToArray();
                    foreach (var subscription in expired)
                        subscription.Status = SubscriptionStatus.Expired;
                    var users = await dbContext.Users.Where(user => userIds.Contains(user.Id)).ToListAsync(stoppingToken);
                    foreach (var user in users)
                    {
                        var hasAnotherActive = await dbContext.Subscriptions.AnyAsync(subscription =>
                            subscription.UserId == user.Id && subscription.Status == SubscriptionStatus.Active && subscription.ExpiresAt > now,
                            stoppingToken);
                        if (!hasAnotherActive)
                            user.TariffPlanId = null;
                    }
                    await dbContext.SaveChangesAsync(stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Помилка синхронізації завершених підписок.");
            }

            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        }
    }
}
