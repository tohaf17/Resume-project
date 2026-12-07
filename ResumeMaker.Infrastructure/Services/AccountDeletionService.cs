using Microsoft.EntityFrameworkCore;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.DTOs.Responses;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Domain.Enums;
using ResumeMaker.Infrastructure.Persistence;
using System.Security.Cryptography;
using System.Text;

namespace ResumeMaker.Infrastructure.Services
{
    public class AccountDeletionService : IAccountDeletionService
    {
        public const string RequiredPhrase = "ВИДАЛИТИ АКАУНТ";
        public static readonly TimeSpan StatusAccessTokenLifetime = TimeSpan.FromMinutes(15);

        private readonly AppDbContext _dbContext;
        private readonly TimeProvider _timeProvider;

        public AccountDeletionService(AppDbContext dbContext, TimeProvider? timeProvider = null)
        {
            _dbContext = dbContext;
            _timeProvider = timeProvider ?? TimeProvider.System;
        }

        public async Task<(AccountDeletionStatusResponse? Response, string? Error)> ScheduleDeletionAsync(
            Guid userId,
            DeleteAccountRequest? request,
            CancellationToken cancellationToken = default)
        {
            if (request is null ||
                !string.Equals(request.ConfirmationPhrase?.Trim(), RequiredPhrase, StringComparison.Ordinal))
            {
                return (null, $"Невірна фраза підтвердження. Очікується: «{RequiredPhrase}».");
            }

            var activeRequest = await _dbContext.AccountDeletionRequests
                .AsNoTracking()
                .Where(r => r.UserId == userId &&
                            (r.Status == AccountDeletionStatus.DeletionScheduled ||
                             r.Status == AccountDeletionStatus.InProgress))
                .OrderByDescending(r => r.RequestedAt)
                .FirstOrDefaultAsync(cancellationToken);

            if (activeRequest is not null)
            {
                return (MapToResponse(activeRequest), null);
            }

            var utcNow = _timeProvider.GetUtcNow().UtcDateTime;
            var statusAccessToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

            await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

            var user = await _dbContext.Users
                .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

            if (user is null)
                return (null, "Користувача не знайдено.");

            // Блокуємо створення нових записів для акаунта
            user.IsDeletionScheduled = true;

            // Миттєво прибираємо публічні посилання користувача
            var userResumes = await _dbContext.Resumes
                .Where(r => r.UserId == userId)
                .ToListAsync(cancellationToken);

            foreach (var resume in userResumes)
            {
                resume.PublicSlug = null;
                resume.PublishedVersionId = null;
            }

            // Відкликаємо всі refresh-токени користувача
            var activeTokens = await _dbContext.RefreshTokens
                .Where(t => t.UserId == userId && t.RevokedAt == null)
                .ToListAsync(cancellationToken);

            foreach (var token in activeTokens)
            {
                token.RevokedAt = utcNow;
            }

            // Негайно відкликаємо OAuth-токени інтеграцій користувача
            var activeOAuthTokens = await _dbContext.IntegrationTokens
                .Where(t => t.UserId == userId && t.RevokedAt == null)
                .ToListAsync(cancellationToken);

            foreach (var oauthToken in activeOAuthTokens)
            {
                oauthToken.RevokedAt = utcNow;
                oauthToken.Status = "Revoked";
                oauthToken.ConcurrencyToken = Guid.NewGuid();
            }

            // Створюємо заявку на фонове видалення
            var deletionRequest = new AccountDeletionRequest
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Status = AccountDeletionStatus.DeletionScheduled,
                AttemptCount = 0,
                RequestedAt = utcNow,
                StatusAccessTokenHash = HashStatusAccessToken(statusAccessToken),
                StatusAccessTokenExpiresAt = utcNow.Add(StatusAccessTokenLifetime)
            };

            _dbContext.AccountDeletionRequests.Add(deletionRequest);
            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return (MapToResponse(deletionRequest, statusAccessToken), null);
        }

        public async Task<AccountDeletionStatusResponse?> GetStatusByRequestIdAsync(
            Guid requestId,
            string? statusAccessToken,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(statusAccessToken))
                return null;

            var tokenHash = HashStatusAccessToken(statusAccessToken);
            var entity = await _dbContext.AccountDeletionRequests
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    r => r.Id == requestId && r.StatusAccessTokenHash == tokenHash,
                    cancellationToken);

            if (entity is null || entity.StatusAccessTokenExpiresAt <= _timeProvider.GetUtcNow().UtcDateTime)
                return null;

            return MapToResponse(entity);
        }

        private static AccountDeletionStatusResponse MapToResponse(
            AccountDeletionRequest entity,
            string? statusAccessToken = null) =>
            new(entity.Id, entity.Status.ToString(), entity.RequestedAt, entity.CompletedAt, statusAccessToken);

        private static string HashStatusAccessToken(string token) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token.Trim())));
    }
}
