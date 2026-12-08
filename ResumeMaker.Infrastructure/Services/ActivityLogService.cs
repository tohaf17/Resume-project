using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.DTOs.Responses;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Infrastructure.Persistence;

namespace ResumeMaker.Infrastructure.Services;

public sealed class ActivityLogService(AppDbContext dbContext) : IActivityLogService
{
    private static readonly HashSet<string> AllowedEventTypes = new(StringComparer.Ordinal)
    {
        "RegistrationPromptShown", "RegistrationCompleted", "ResumeCreated", "ResumeExported",
        "TemplateCreated", "TemplateUpdated", "TemplateDeleted", "PaymentReceived",
        "IntegrationConnected", "IntegrationDisconnected", "ExportAudit",
        "LinkedInProfileImported", "ResumeExportedToGoogleDrive"
    };

    public async Task<ActivityLogPageResponse> GetPageAsync(ActivityLogQueryRequest request, CancellationToken cancellationToken = default)
    {
        Validate(request, 100);
        var query = BuildQuery(request);
        var total = await query.CountAsync(cancellationToken);
        var rows = await query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip((request.Page - 1) * request.PageSize).Take(request.PageSize)
            .Select(x => new ActivityLogRow(x.Id, x.UserId, x.ActorRole, x.EventType, x.EventData, x.CreatedAt, x.CorrelationId))
            .ToListAsync(cancellationToken);
        return new ActivityLogPageResponse(rows.Select(ToResponse).ToList(), total, request.Page, request.PageSize);
    }

    public async Task<IReadOnlyList<ActivityLogItemResponse>> GetForExportAsync(ActivityLogQueryRequest request, int limit, CancellationToken cancellationToken = default)
    {
        Validate(request, limit);
        var query = BuildQuery(request);
        var rows = await query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Take(limit + 1)
            .Select(x => new ActivityLogRow(x.Id, x.UserId, x.ActorRole, x.EventType, x.EventData, x.CreatedAt, x.CorrelationId))
            .ToListAsync(cancellationToken);
        return rows.Select(ToResponse).ToList();
    }

    public async Task<bool> PublishAsync(string eventType, Guid? userId, string? actorRole,
        IReadOnlyDictionary<string, string?> eventData, string? ipAddress = null,
        string? correlationId = null, Guid? eventId = null, CancellationToken cancellationToken = default)
    {
        if (!AllowedEventTypes.Contains(eventType)) return false;
        var safeData = eventData.Where(x => AllowedDataKeys.Contains(x.Key))
            .Take(20).ToDictionary(x => x.Key, x => x.Value);
        var id = eventId ?? Guid.NewGuid();
        if (await dbContext.ActivityLogs.AnyAsync(x => x.EventId == id, cancellationToken)) return false;
        dbContext.ActivityLogs.Add(new ActivityLog
        {
            Id = Guid.NewGuid(),
            EventId = id,
            UserId = userId,
            ActorRole = actorRole,
            EventType = eventType,
            EventData = JsonSerializer.Serialize(safeData),
            IpAddress = MinimizeIp(ipAddress),
            CorrelationId = correlationId,
            CreatedAt = DateTime.UtcNow
        });
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    private IQueryable<ActivityLog> BuildQuery(ActivityLogQueryRequest request)
    {
        var query = dbContext.ActivityLogs.AsNoTracking();
        if (request.From.HasValue) query = query.Where(x => x.CreatedAt >= DateTime.SpecifyKind(request.From.Value, DateTimeKind.Utc));
        if (request.To.HasValue) query = query.Where(x => x.CreatedAt < DateTime.SpecifyKind(request.To.Value, DateTimeKind.Utc));
        if (!string.IsNullOrWhiteSpace(request.EventType))
        {
            if (!AllowedEventTypes.Contains(request.EventType)) throw new ArgumentException("Недозволений тип події.");
            query = query.Where(x => x.EventType == request.EventType);
        }
        return query;
    }

    private static void Validate(ActivityLogQueryRequest request, int maxPageSize)
    {
        if (request.Page < 1 || request.PageSize is < 1 or > 100) throw new ArgumentException("Некоректна пагінація.");
        if (request.From.HasValue && request.To.HasValue && request.From > request.To) throw new ArgumentException("from не може бути більшим за to.");
        if (!string.IsNullOrWhiteSpace(request.EventType) && !AllowedEventTypes.Contains(request.EventType)) throw new ArgumentException("Недозволений тип події.");
    }

    private static string? MinimizeIp(string? ip) => string.IsNullOrWhiteSpace(ip) ? null : ip.Contains(':') ? "ipv6" : string.Join('.', ip.Split('.').Take(3)) + ".0";
    private static readonly HashSet<string> AllowedDataKeys = new(StringComparer.OrdinalIgnoreCase) { "format", "status", "templateId", "sourcePage", "trigger", "tariffPlanId", "amount", "currency", "reason", "provider", "mode", "jobId", "resumeId" };
    private static ActivityLogItemResponse ToResponse(ActivityLogRow row) => new(row.Id, row.UserId, row.ActorRole, row.EventType,
        JsonSerializer.Deserialize<Dictionary<string, string?>>(row.EventData) ?? new(), row.CreatedAt, row.CorrelationId);
    private sealed record ActivityLogRow(Guid Id, Guid? UserId, string? ActorRole, string EventType, string EventData, DateTime CreatedAt, string? CorrelationId);
}
