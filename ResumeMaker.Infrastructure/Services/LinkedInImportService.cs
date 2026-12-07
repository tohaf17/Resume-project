using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using ResumeMaker.Application.DTOs.Integrations;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Domain.Enums;
using ResumeMaker.Infrastructure.Persistence;

namespace ResumeMaker.Infrastructure.Services;

public sealed class LinkedInImportService(
    AppDbContext dbContext,
    IOAuthIntegrationService integrationService,
    IOAuthProviderClient providerClient,
    TimeProvider timeProvider,
    IActivityLogService? activityLogService = null) : ILinkedInImportService
{
    public async Task<LinkedInImportResponse?> ImportAsync(
        Guid userId,
        LinkedInImportRequest request,
        CancellationToken cancellationToken = default)
    {
        var mode = string.IsNullOrWhiteSpace(request.Mode) ? "preview" : request.Mode.Trim().ToLowerInvariant();
        if (mode is not ("preview" or "apply"))
            throw new ArgumentException("mode має бути 'preview' або 'apply'.");
        if (mode == "apply" && request.ResumeId is null)
            throw new ArgumentException("Для режиму 'apply' потрібен resumeId.");

        Domain.Entities.Resume? resume = null;
        if (request.ResumeId is { } resumeId)
        {
            resume = await dbContext.Resumes
                .FirstOrDefaultAsync(r => r.Id == resumeId && r.UserId == userId, cancellationToken);
            if (resume is null)
                return null;
        }

        // Only the current user's own grant is used; admin test grants are never shared.
        var (_, accessToken) = await integrationService.GetValidUserAccessTokenAsync(
            userId, IntegrationProvider.LinkedIn, cancellationToken);

        var profile = await providerClient.FetchLinkedInProfileAsync(accessToken, cancellationToken);

        var personalInfo = new GuestPersonalInfoDto
        {
            FullName = Truncate(profile.FullName, 150) ?? string.Empty,
            JobTitle = Truncate(profile.JobTitle, 150),
            Email = Truncate(profile.Email, 256),
            Location = Truncate(profile.Location, 150),
            Summary = Truncate(profile.Summary, 2000)
        };

        var availableFields = new List<string>();
        if (!string.IsNullOrWhiteSpace(personalInfo.FullName)) availableFields.Add("fullName");
        if (!string.IsNullOrWhiteSpace(personalInfo.JobTitle)) availableFields.Add("jobTitle");
        if (!string.IsNullOrWhiteSpace(personalInfo.Email)) availableFields.Add("email");
        if (!string.IsNullOrWhiteSpace(personalInfo.Location)) availableFields.Add("location");
        if (!string.IsNullOrWhiteSpace(personalInfo.Summary)) availableFields.Add("summary");

        var applied = false;
        if (mode == "apply" && resume is not null && availableFields.Count > 0)
        {
            resume.ContentJson = MergePersonalInfo(resume.ContentJson, personalInfo);
            resume.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;
            await dbContext.SaveChangesAsync(cancellationToken);
            applied = true;
        }

        if (activityLogService is not null)
        {
            await activityLogService.PublishAsync(
                "LinkedInProfileImported",
                userId,
                "User",
                new Dictionary<string, string?>
                {
                    ["provider"] = "linkedin",
                    ["mode"] = mode,
                    ["resumeId"] = resume?.Id.ToString()
                },
                cancellationToken: cancellationToken);
        }

        return new LinkedInImportResponse(
            mode,
            applied,
            resume?.Id,
            personalInfo,
            availableFields,
            profile.Warnings);
    }

    internal static string MergePersonalInfo(string? contentJson, GuestPersonalInfoDto imported)
    {
        JsonObject root;
        try
        {
            root = JsonNode.Parse(string.IsNullOrWhiteSpace(contentJson) ? "{}" : contentJson) as JsonObject ?? new JsonObject();
        }
        catch (JsonException)
        {
            root = new JsonObject();
        }

        var key = root.Select(p => p.Key)
            .FirstOrDefault(k => string.Equals(k, "personalInfo", StringComparison.OrdinalIgnoreCase)) ?? "personalInfo";
        if (root[key] is not JsonObject personal)
        {
            personal = new JsonObject();
            root[key] = personal;
        }

        SetIfPresent(personal, "fullName", imported.FullName);
        SetIfPresent(personal, "jobTitle", imported.JobTitle);
        SetIfPresent(personal, "email", imported.Email);
        SetIfPresent(personal, "location", imported.Location);
        SetIfPresent(personal, "summary", imported.Summary);

        return root.ToJsonString();
    }

    private static void SetIfPresent(JsonObject target, string name, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return;

        var existingKey = target.Select(p => p.Key)
            .FirstOrDefault(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase)) ?? name;
        target[existingKey] = value;
    }

    private static string? Truncate(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().Length <= max ? value.Trim() : value.Trim()[..max];
}
