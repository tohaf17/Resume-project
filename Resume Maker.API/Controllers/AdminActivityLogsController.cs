using System.Globalization;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.Interfaces.Services;

namespace Resume_Maker.Controllers;

[ApiController]
[Route("api/admin/logs")]
[Authorize(Roles = "Admin")]
public sealed class AdminActivityLogsController(IActivityLogService activityLogService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] ActivityLogQueryRequest request, CancellationToken cancellationToken)
    {
        try { return Ok(await activityLogService.GetPageAsync(Normalize(request), cancellationToken)); }
        catch (ArgumentException ex) { return BadRequest(new { code = "INVALID_LOG_FILTER", message = ex.Message }); }
    }

    [HttpGet("export/csv")]
    public async Task<IActionResult> ExportCsv([FromQuery] ActivityLogQueryRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var items = await activityLogService.GetForExportAsync(Normalize(request), 100_000, cancellationToken);
            if (items.Count > 100_000) return UnprocessableEntity(new { code = "EXPORT_LIMIT", message = "Зменште вибірку або використайте асинхронний експорт." });
            var sb = new StringBuilder("id,userId,eventType,createdAt,eventData\r\n");
            foreach (var item in items) sb.AppendLine(string.Join(',', Escape(item.Id.ToString()), Escape(item.UserId?.ToString()), Escape(item.EventType), Escape(item.CreatedAt.ToString("O", CultureInfo.InvariantCulture)), Escape(JsonSerializer.Serialize(item.EventData))));
            return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray(), "text/csv; charset=utf-8", "activity-logs.csv");
        }
        catch (ArgumentException ex) { return BadRequest(new { code = "INVALID_LOG_FILTER", message = ex.Message }); }
    }

    [HttpGet("export/pdf")]
    public async Task<IActionResult> ExportPdf([FromQuery] ActivityLogQueryRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var items = await activityLogService.GetForExportAsync(Normalize(request), 5_000, cancellationToken);
            if (items.Count > 5_000) return UnprocessableEntity(new { code = "EXPORT_LIMIT", message = "Зменште вибірку або використайте CSV." });
            QuestPDF.Settings.License = LicenseType.Community;
            var pdf = Document.Create(document => document.Page(page =>
            {
                page.Margin(30); page.Header().Text("Activity logs").FontSize(18).Bold();
                page.Content().Table(table =>
                {
                    table.ColumnsDefinition(columns => { columns.RelativeColumn(2); columns.RelativeColumn(2); columns.RelativeColumn(2); columns.RelativeColumn(3); });
                    table.Header(header => { header.Cell().Text("Event").Bold(); header.Cell().Text("User").Bold(); header.Cell().Text("Created UTC").Bold(); header.Cell().Text("Data").Bold(); });
                    foreach (var item in items) { table.Cell().Text(item.EventType); table.Cell().Text(item.UserId?.ToString() ?? "guest"); table.Cell().Text(item.CreatedAt.ToString("u")); table.Cell().Text(JsonSerializer.Serialize(item.EventData)); }
                });
                page.Footer().AlignCenter().Text(text => { text.CurrentPageNumber(); text.Span(" / "); text.TotalPages(); });
            })).GeneratePdf();
            return File(pdf, "application/pdf", "activity-logs.pdf");
        }
        catch (ArgumentException ex) { return BadRequest(new { code = "INVALID_LOG_FILTER", message = ex.Message }); }
    }

    private static ActivityLogQueryRequest Normalize(ActivityLogQueryRequest request)
    {
        var to = request.To;
        if (to.HasValue && to.Value.TimeOfDay == TimeSpan.Zero) to = to.Value.Date.AddDays(1);
        return request with { From = request.From?.ToUniversalTime(), To = to?.ToUniversalTime() };
    }

    private static string Escape(string? value) { var text = value ?? string.Empty; if (text.Length > 0 && "=+-@\t\r".Contains(text[0])) text = "'" + text; return $"\"{text.Replace("\"", "\"\"")}\""; }
}
