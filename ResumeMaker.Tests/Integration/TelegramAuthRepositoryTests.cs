using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Domain.Enums;
using ResumeMaker.Infrastructure.Persistence;
using ResumeMaker.Infrastructure.Repositories;
using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace ResumeMaker.Tests.Integration
{
    public class TelegramAuthRepositoryTests : IDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly AppDbContext _context;
        private readonly TelegramAuthRepository _repository;

        public TelegramAuthRepositoryTests()
        {
            _connection = new SqliteConnection("DataSource=:memory:");
            _connection.Open();

            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(_connection)
                .Options;

            _context = new AppDbContext(options);
            _context.Database.EnsureCreated(); 

            _repository = new TelegramAuthRepository(_context);
        }

        // Тест 1: Додавання запису
        [Fact]
        public async Task AddAsync_ValidAuthRequest_PersistsEntityInDatabase()
        {
            var request = new TelegramAuthRequest
            {
                Id = Guid.NewGuid(),
                Status = StatusRequest.Pending,
                TelegramChatId = 123456789,
                TelegramUsername = "test_user",
                CodeHash = "hash_123",
                Attempts = 0
            };

            await _repository.AddAsync(request);
            await _repository.SaveChangesAsync();

            _context.ChangeTracker.Clear(); 
            var saved = await _repository.GetByIdAsync(request.Id);

            Assert.NotNull(saved);
            Assert.Equal("test_user", saved.TelegramUsername);
            Assert.Equal(123456789, saved.TelegramChatId);
            Assert.Equal(StatusRequest.Pending, saved.Status);
        }

        // Тест 2: Редагування запису
        [Fact]
        public async Task Update_ModifiedAuthRequest_UpdatesEntityInDatabase()
        {
            var request = new TelegramAuthRequest
            {
                Id = Guid.NewGuid(),
                Status = StatusRequest.Pending,
                TelegramUsername = "old_username",
                Attempts = 0
            };

            await _repository.AddAsync(request);
            await _repository.SaveChangesAsync();

            request.Status = StatusRequest.Confirmed;
            request.TelegramUsername = "updated_username";
            request.Attempts = 2;

            _repository.Update(request);
            await _repository.SaveChangesAsync();

            _context.ChangeTracker.Clear();
            var updated = await _repository.GetByIdAsync(request.Id);

            Assert.NotNull(updated);
            Assert.Equal(StatusRequest.Confirmed, updated.Status);
            Assert.Equal("updated_username", updated.TelegramUsername);
            Assert.Equal(2, updated.Attempts);
        }

        // Тест 3: Видалення запису
        [Fact]
        public async Task Delete_ExistingAuthRequest_RemovesEntityFromDatabase()
        {
            var request = new TelegramAuthRequest
            {
                Id = Guid.NewGuid(),
                Status = StatusRequest.Pending,
                TelegramUsername = "to_delete"
            };

            await _repository.AddAsync(request);
            await _repository.SaveChangesAsync();

            _repository.Delete(request);
            await _repository.SaveChangesAsync();

            _context.ChangeTracker.Clear();
            var deleted = await _repository.GetByIdAsync(request.Id);

            Assert.Null(deleted);
        }

        // Тест 4: Вибірка за період із сортуванням
        [Fact]
        public async Task GetByPeriodAsync_RequestsInsideAndOutsidePeriod_ReturnsFilteredAndSorted()
        {
            var baseDate = new DateTime(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc);

            var outOfRangeBefore = new TelegramAuthRequest { Id = Guid.NewGuid(), TelegramUsername = "before", CreatedAt = baseDate.AddDays(-5) };
            var inRangeLatest = new TelegramAuthRequest { Id = Guid.NewGuid(), TelegramUsername = "latest", CreatedAt = baseDate.AddHours(5) };
            var inRangeEarliest = new TelegramAuthRequest { Id = Guid.NewGuid(), TelegramUsername = "earliest", CreatedAt = baseDate.AddHours(1) };
            var inRangeMiddle = new TelegramAuthRequest { Id = Guid.NewGuid(), TelegramUsername = "middle", CreatedAt = baseDate.AddHours(3) };
            var outOfRangeAfter = new TelegramAuthRequest { Id = Guid.NewGuid(), TelegramUsername = "after", CreatedAt = baseDate.AddDays(5) };

            await _repository.AddAsync(outOfRangeBefore);
            await _repository.AddAsync(inRangeLatest);
            await _repository.AddAsync(inRangeEarliest);
            await _repository.AddAsync(inRangeMiddle);
            await _repository.AddAsync(outOfRangeAfter);
            await _repository.SaveChangesAsync();

            var from = baseDate;
            var to = baseDate.AddDays(1);

            var ascendingResult = await _repository.GetByPeriodAsync(from, to, descending: false);

            Assert.Equal(3, ascendingResult.Count);
            Assert.Equal("earliest", ascendingResult[0].TelegramUsername);
            Assert.Equal("middle", ascendingResult[1].TelegramUsername);
            Assert.Equal("latest", ascendingResult[2].TelegramUsername);

            var descendingResult = await _repository.GetByPeriodAsync(from, to, descending: true);

            Assert.Equal(3, descendingResult.Count);
            Assert.Equal("latest", descendingResult[0].TelegramUsername);
            Assert.Equal("middle", descendingResult[1].TelegramUsername);
            Assert.Equal("earliest", descendingResult[2].TelegramUsername);
        }

        public void Dispose()
        {
            _context.Dispose();
            _connection.Close();
            _connection.Dispose();
        }
    }
}