using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Application.Options;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Domain.Enums;
using ResumeMaker.Infrastructure.Persistence;
using ResumeMaker.Infrastructure.Repositories;
using ResumeMaker.Infrastructure.Services;
using System;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Xunit;

namespace ResumeMaker.Tests.Integration
{
    public class TelegramAuthEndToEndTests : IDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly AppDbContext _context;
        private readonly TelegramAuthRepository _telegramAuthRepository;
        private readonly UserRepository _userRepository;
        private readonly TelegramAuthService _authService;

        public TelegramAuthEndToEndTests()
        {
            _connection = new SqliteConnection("DataSource=:memory:");
            _connection.Open();

            var dbOptions = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(_connection)
                .Options;

            _context = new AppDbContext(dbOptions);
            _context.Database.EnsureCreated();
            
            _telegramAuthRepository = new TelegramAuthRepository(_context);
            _userRepository = new UserRepository(_context);

            var botOptions = Options.Create(new TelegramBotOptions
            {
                Username = "resume_maker_test_bot",
                Token = "test_bot_token"
            });

            var jwtGenerator = new StubJwtTokenGenerator();

            _authService = new TelegramAuthService(
                _telegramAuthRepository,
                _userRepository,
                botOptions,
                jwtGenerator);
        }

        [Fact]
        public async Task VerifyAuthAsync_ValidOtpCode_ConfirmsRequestAndRegistersUserInDatabase()
        {
            const long telegramChatId = 987654321;
            const string telegramUsername = "e2e_test_user";

            var initResponse = await _authService.InitAsync();
            var otpCode = await _authService.IssueCodeAsync(initResponse.RequestId, telegramUsername, telegramChatId);
            Assert.NotNull(otpCode);

            var (verifyResponse, error) = await _authService.VerifyAuthAsync(
                new VerifyTelegramAuthRequest(initResponse.RequestId, otpCode));

            Assert.Null(error);
            Assert.NotNull(verifyResponse);
            Assert.True(verifyResponse.IsNewUser);
            Assert.Equal(telegramUsername, verifyResponse.User.TelegramUsername);

            _context.ChangeTracker.Clear();

            var confirmedRequest = await _telegramAuthRepository.GetByIdAsync(initResponse.RequestId);
            Assert.NotNull(confirmedRequest);
            Assert.Equal(StatusRequest.Confirmed, confirmedRequest.Status);

            var savedUser = await _userRepository.GetUserByTelegramIdAsync(telegramChatId);
            Assert.NotNull(savedUser);
            Assert.Equal(verifyResponse.User.Id, savedUser.Id);
            Assert.Equal(UserRole.User, savedUser.Role);

            var expectedTokenHash = Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(verifyResponse.RefreshToken)));
            var savedRefreshToken = await _userRepository.GetRefreshTokenByHashAsync(expectedTokenHash);
            Assert.NotNull(savedRefreshToken);
            Assert.Equal(savedUser.Id, savedRefreshToken.UserId);
        }

        [Fact]
        public async Task VerifyAuthAsync_AlreadyConfirmedRequest_ReturnsErrorAndRejectsSecondUse()
        {
            var initResponse = await _authService.InitAsync();
            var otpCode = await _authService.IssueCodeAsync(initResponse.RequestId, "e2e_test_user", 987654321);
            Assert.NotNull(otpCode);

            var (firstResponse, firstError) = await _authService.VerifyAuthAsync(
                new VerifyTelegramAuthRequest(initResponse.RequestId, otpCode));
            Assert.Null(firstError);
            Assert.NotNull(firstResponse);

            var (secondResponse, secondError) = await _authService.VerifyAuthAsync(
                new VerifyTelegramAuthRequest(initResponse.RequestId, otpCode));

            Assert.Null(secondResponse);
            Assert.NotNull(secondError);
        }

        public void Dispose()
        {
            _context.Dispose();
            _connection.Close();
            _connection.Dispose();
        }

        private sealed class StubJwtTokenGenerator : IJwtTokenGenerator
        {
            public string GenerateAccessToken(User user, Guid? sessionId = null)
            {

                return $"test-access-token-{user.Id}";
            }

            public (string RawToken, string TokenHash, DateTime ExpiresAt) GenerateRefreshToken()
            {
                var rawToken = $"raw-refresh-{Guid.NewGuid():N}";
                var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));
                return (rawToken, hash, DateTime.UtcNow.AddDays(7));
            }
        }
    }
}