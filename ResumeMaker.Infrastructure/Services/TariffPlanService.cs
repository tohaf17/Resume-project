using Microsoft.EntityFrameworkCore;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.DTOs.Responses;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Infrastructure.Persistence;

namespace ResumeMaker.Infrastructure.Services;

public sealed class TariffPlanService(AppDbContext dbContext, TimeProvider timeProvider) : ITariffPlanService
{
    private static readonly HashSet<string> AllowedCurrencies = ["UAH", "USD", "EUR"];

    public async Task<(TariffPlanResponse? Response, string? Error, bool Conflict)> CreateAsync(
        CreateTariffPlanRequest request,
        CancellationToken cancellationToken = default)
    {
        var validation = Validate(request.Name, request.Price, request.Currency, request.DurationDays);
        if (validation is not null)
            return (null, validation, false);

        var name = request.Name!.Trim();
        if (await dbContext.TariffPlans.AnyAsync(plan => plan.Name == name, cancellationToken))
            return (null, "Тариф із такою назвою вже існує.", true);

        var featureIds = request.FeatureIds?.Distinct().ToArray() ?? [];
        var features = await dbContext.Features.Where(feature => featureIds.Contains(feature.Id)).ToListAsync(cancellationToken);
        if (features.Count != featureIds.Length)
            return (null, "Один або кілька featureId не існують.", false);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var plan = new TariffPlan
        {
            Id = Guid.NewGuid(),
            Name = name,
            Price = request.Price,
            Currency = request.Currency!.Trim().ToUpperInvariant(),
            DurationDays = request.DurationDays,
            IsActive = request.IsActive,
            CreatedAt = now,
            UpdatedAt = now
        };
        dbContext.TariffPlans.Add(plan);
        foreach (var feature in features)
            plan.Features.Add(new TariffPlanFeature { TariffPlanId = plan.Id, FeatureId = feature.Id, Feature = feature });
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (Map(plan, features), null, false);
    }

    public async Task<(TariffPlanResponse? Response, string? Error, bool Conflict)> UpdateAsync(
        Guid id,
        UpdateTariffPlanRequest request,
        CancellationToken cancellationToken = default)
    {
        var plan = await dbContext.TariffPlans.Include(p => p.Features).ThenInclude(link => link.Feature)
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (plan is null)
            return (null, null, false);

        var validation = Validate(request.Name, request.Price, request.Currency, request.DurationDays);
        if (validation is not null)
            return (null, validation, false);
        if (string.IsNullOrWhiteSpace(request.RowVersion))
            return (null, "Для оновлення потрібен rowVersion.", true);

        byte[] rowVersion;
        try { rowVersion = Convert.FromBase64String(request.RowVersion); }
        catch (FormatException) { return (null, "Некоректний rowVersion.", true); }

        var name = request.Name!.Trim();
        if (await dbContext.TariffPlans.AnyAsync(p => p.Id != id && p.Name == name, cancellationToken))
            return (null, "Тариф із такою назвою вже існує.", true);

        var featureIds = request.FeatureIds?.Distinct().ToArray() ?? [];
        var features = await dbContext.Features.Where(feature => featureIds.Contains(feature.Id)).ToListAsync(cancellationToken);
        if (features.Count != featureIds.Length)
            return (null, "Один або кілька featureId не існують.", false);

        dbContext.Entry(plan).Property(p => p.RowVersion).OriginalValue = rowVersion;
        plan.Name = name;
        plan.Price = request.Price;
        plan.Currency = request.Currency!.Trim().ToUpperInvariant();
        plan.DurationDays = request.DurationDays;
        plan.IsActive = request.IsActive;
        plan.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;
        dbContext.TariffPlanFeatures.RemoveRange(plan.Features);
        foreach (var feature in features)
            plan.Features.Add(new TariffPlanFeature { TariffPlanId = plan.Id, FeatureId = feature.Id, Feature = feature });

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return (Map(plan, features), null, false);
        }
        catch (DbUpdateConcurrencyException)
        {
            return (null, "Тариф уже змінено іншим користувачем.", true);
        }
    }

    public async Task<TariffPlanResponse?> GetByIdAsync(Guid id, bool activeOnly, CancellationToken cancellationToken = default)
    {
        IQueryable<TariffPlan> query = dbContext.TariffPlans.AsNoTracking().Include(p => p.Features).ThenInclude(link => link.Feature)
            .Where(p => p.Id == id);
        if (activeOnly)
            query = query.Where(p => p.IsActive);
        var plan = await query.FirstOrDefaultAsync(cancellationToken);
        return plan is null ? null : Map(plan, plan.Features.Select(link => link.Feature).ToList());
    }

    public async Task<TariffPlanListResponse> GetPageAsync(int page, int pageSize, bool? isActive, CancellationToken cancellationToken = default)
    {
        IQueryable<TariffPlan> query = dbContext.TariffPlans.AsNoTracking().Include(p => p.Features).ThenInclude(link => link.Feature);
        if (isActive.HasValue)
            query = query.Where(p => p.IsActive == isActive.Value);
        var total = await query.CountAsync(cancellationToken);
        var plans = await query.OrderBy(p => p.Price).ThenBy(p => p.Name).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return new TariffPlanListResponse(plans.Select(plan => Map(plan, plan.Features.Select(link => link.Feature).ToList())).ToList(), total, page, pageSize);
    }

    public async Task<(bool Found, bool InUse, string? Error)> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var plan = await dbContext.TariffPlans.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (plan is null)
            return (false, false, null);
        var inUse = plan.Price == 0 || await dbContext.Payments.AnyAsync(payment => payment.TariffPlanId == id, cancellationToken) ||
                    await dbContext.Subscriptions.AnyAsync(subscription => subscription.TariffPlanId == id, cancellationToken);
        if (inUse)
            return (true, true, plan.Price == 0 ? "TARIFF_IN_USE_FREE_PLAN" : "TARIFF_IN_USE");
        dbContext.TariffPlans.Remove(plan);
        await dbContext.SaveChangesAsync(cancellationToken);
        return (true, false, null);
    }

    private static string? Validate(string? name, decimal price, string? currency, int durationDays)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 100) return "Name є обов'язковим і має містити до 100 символів.";
        if (price < 0) return "Price не може бути від'ємним.";
        if (string.IsNullOrWhiteSpace(currency) || !AllowedCurrencies.Contains(currency.Trim().ToUpperInvariant())) return "Валюта не підтримується.";
        if (price > 0 && durationDays <= 0) return "Paid-тариф має мати додатну тривалість.";
        if (durationDays < 0) return "DurationDays не може бути від'ємним.";
        return null;
    }

    private static TariffPlanResponse Map(TariffPlan plan, IReadOnlyCollection<Feature> features) =>
        new(plan.Id, plan.Name, plan.Price, plan.Currency, plan.DurationDays, plan.IsActive,
            features.OrderBy(feature => feature.Code).Select(feature => new FeatureResponse(feature.Id, feature.Code, feature.Name)).ToList(),
            Convert.ToBase64String(plan.RowVersion ?? Array.Empty<byte>()));
}
