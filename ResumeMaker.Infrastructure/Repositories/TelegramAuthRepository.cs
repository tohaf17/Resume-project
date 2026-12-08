using Microsoft.EntityFrameworkCore;
using ResumeMaker.Application.Interfaces.Repositories;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Infrastructure.Persistence;
using System;
using System.Collections.Generic;
using System.Text;

namespace ResumeMaker.Infrastructure.Repositories
{
    public class TelegramAuthRepository : ITelegramAuthRepository
    {
        private readonly AppDbContext _context;
        public TelegramAuthRepository(AppDbContext context)
        {
            _context = context;
        }
        public async Task AddAsync(TelegramAuthRequest request, CancellationToken token = default!)
        {
            await _context.TelegramAuthRequests.AddAsync(request, token);
        }
        public async Task SaveChangesAsync(CancellationToken token = default!)
        {
            await _context.SaveChangesAsync(token);
        }

        public async Task<TelegramAuthRequest?> GetByIdAsync(Guid id, CancellationToken token = default)
        {
            return await _context.TelegramAuthRequests.FindAsync([id], token);
        }
        public void Update(TelegramAuthRequest request)
        {
            _context.TelegramAuthRequests.Update(request);
        }

        public void Delete(TelegramAuthRequest request)
        {
            _context.TelegramAuthRequests.Remove(request);
        }

        public async Task<IReadOnlyList<TelegramAuthRequest>> GetByPeriodAsync(
            DateTime from,
            DateTime to,
            bool descending = false,
            CancellationToken token = default)
        {
            var query = _context.TelegramAuthRequests
                .AsNoTracking()
                .Where(r => r.CreatedAt >= from && r.CreatedAt <= to);

            query = descending
                ? query.OrderByDescending(r => r.CreatedAt)
                : query.OrderBy(r => r.CreatedAt);

            return await query.ToListAsync(token);
        }
    }
}
