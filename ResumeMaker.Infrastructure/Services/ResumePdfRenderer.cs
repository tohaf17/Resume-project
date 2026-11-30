using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using ResumeMaker.Application.DTOs.Request;

namespace ResumeMaker.Infrastructure.Services;

public sealed class ResumePdfRenderer
{
    public byte[] Render(GuestResumeContentDto content)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        var personal = content.PersonalInfo;

        return Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(40);
            page.DefaultTextStyle(style => style.FontSize(11));
            page.Content().Column(column =>
            {
                column.Spacing(7);
                void AddOptionalText(string? text)
                {
                    if (!string.IsNullOrWhiteSpace(text))
                        column.Item().Text(text);
                }

                column.Item().Text(string.IsNullOrWhiteSpace(personal.FullName) ? "Резюме" : personal.FullName)
                    .FontSize(24).Bold();
                if (!string.IsNullOrWhiteSpace(personal.JobTitle))
                    column.Item().Text(personal.JobTitle).FontSize(14);
                AddOptionalText(string.Join("  |  ", new[] { personal.Email, personal.Phone, personal.Location }
                    .Where(value => !string.IsNullOrWhiteSpace(value))));
                AddOptionalText(personal.Summary);

                if (content.Experience.Count > 0)
                    column.Item().PaddingTop(8).Text("Досвід").FontSize(15).Bold();

                foreach (var experience in content.Experience)
                {
                    column.Item().Text($"{experience.Position} · {experience.Company}").Bold();
                    AddOptionalText(FormatDates(experience.StartDate,
                        experience.IsCurrent ? "дотепер" : experience.EndDate));
                    AddOptionalText(experience.Description);
                }

                if (content.Education.Count > 0)
                    column.Item().PaddingTop(8).Text("Освіта").FontSize(15).Bold();

                foreach (var education in content.Education)
                {
                    column.Item().Text(education.Institution).Bold();
                    AddOptionalText(string.Join(" · ", new[] { education.Degree, education.FieldOfStudy }
                        .Where(value => !string.IsNullOrWhiteSpace(value))));
                    AddOptionalText(FormatDates(education.StartDate, education.EndDate));
                }
            });
        })).GeneratePdf();
    }

    private static string FormatDates(string? start, string? end) =>
        string.Join(" – ", new[] { start, end }.Where(value => !string.IsNullOrWhiteSpace(value)));
}
