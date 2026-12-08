using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using ResumeMaker.Application.DTOs.Export;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Domain.Entities;

namespace ResumeMaker.Infrastructure.Services;

public sealed class PdfResumeDocumentGenerator : IResumeDocumentGenerator
{
    public static readonly Guid ModernTwoColumnTemplateId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    private static readonly HashSet<string> SerifFonts = new(StringComparer.OrdinalIgnoreCase)
    {
        "Georgia",
        "Playfair Display",
        "Lora",
        "Merriweather",
        "Times New Roman"
    };

    static PdfResumeDocumentGenerator()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public ExportFormat Format => ExportFormat.Pdf;

    public async Task<byte[]> GenerateAsync(
        ExportSnapshot snapshot,
        Stream? photoStream,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var rawJson = string.IsNullOrWhiteSpace(snapshot.ContentJson) ? "{}" : snapshot.ContentJson;
        using var doc = JsonDocument.Parse(rawJson);
        var root = doc.RootElement;

        if (root.ValueKind != JsonValueKind.Object)
            throw new JsonException("ContentJson must be a JSON object.");

        byte[]? photoBytes = null;
        if (photoStream is not null)
        {
            await using var ms = new MemoryStream();
            await photoStream.CopyToAsync(ms, cancellationToken);
            if (ms.Length > 0 && IsValidRasterImage(ms.ToArray()))
                photoBytes = ms.ToArray();
        }

        cancellationToken.ThrowIfCancellationRequested();

        var language = ResolveLanguage(snapshot.Language);
        var accentColor = ResolveAccentColor(snapshot.ColorScheme);
        var fontFamily = ResolveFontFamily(snapshot.FontFamily);
        var sectionOrder = ResolveBlocksOrder(snapshot.BlocksOrder);
        var isTwoColumn = snapshot.TemplateId == ModernTwoColumnTemplateId;

        return Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(isTwoColumn ? 24 : 36);
            page.DefaultTextStyle(style => style
                .FontFamily(fontFamily)
                .FontSize(10.5f)
                .FontColor("#1F2937"));

            if (isTwoColumn)
                RenderTwoColumnPage(page, root, snapshot.Title, photoBytes, language, accentColor, sectionOrder);
            else
                RenderSingleColumnPage(page, root, snapshot.Title, photoBytes, language, accentColor, sectionOrder);

            page.Footer().AlignCenter().Text(text =>
            {
                text.DefaultTextStyle(s => s.FontSize(9).FontColor("#6B7280"));
                text.CurrentPageNumber();
                text.Span(" / ");
                text.TotalPages();
            });
        })).GeneratePdf();
    }

    private static void RenderSingleColumnPage(
        PageDescriptor page,
        JsonElement root,
        string fallbackTitle,
        byte[]? photoBytes,
        string language,
        string accentColor,
        IReadOnlyList<string> sectionOrder)
    {
        page.Content().Column(column =>
        {
            column.Spacing(8);
            var rendered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var sectionKey in sectionOrder)
            {
                var normalized = NormalizeSectionKey(sectionKey);
                if (rendered.Add(normalized))
                    RenderSectionByKey(column, root, normalized, fallbackTitle, photoBytes, language, accentColor);
            }

            foreach (var defaultKey in DefaultSectionOrder)
            {
                if (rendered.Add(defaultKey))
                    RenderSectionByKey(column, root, defaultKey, fallbackTitle, photoBytes, language, accentColor);
            }
        });
    }

    private static void RenderTwoColumnPage(
        PageDescriptor page,
        JsonElement root,
        string fallbackTitle,
        byte[]? photoBytes,
        string language,
        string accentColor,
        IReadOnlyList<string> sectionOrder)
    {
        var personal = GetObjectProperty(root, "personalInfo", "personal", "basics");
        var source = personal.ValueKind == JsonValueKind.Object ? personal : root;
        var fullName = GetStringProperty(source, "fullName", "name")
                       ?? (string.IsNullOrWhiteSpace(fallbackTitle) ? GetLocalizedLabel("defaultTitle", language) : fallbackTitle);
        var jobTitle = GetStringProperty(source, "jobTitle", "position", "headline");
        var email = GetStringProperty(source, "email");
        var phone = GetStringProperty(source, "phone", "phoneNumber");
        var location = GetStringProperty(source, "location", "city");
        var website = GetStringProperty(source, "website", "url", "linkedin");

        page.Content().Row(row =>
        {
            row.Spacing(16);

            row.ConstantItem(185)
                .Background("#0F172A")
                .Padding(16)
                .Column(sidebar =>
                {
                    sidebar.Spacing(10);

                    if (photoBytes is { Length: > 0 })
                    {
                        sidebar.Item().AlignCenter().Width(84).Height(84).Image(photoBytes).FitArea();
                    }

                    sidebar.Item().Column(contacts =>
                    {
                        contacts.Spacing(3);
                        contacts.Item().Text(GetLocalizedLabel("contacts", language))
                            .FontSize(9.5f).Bold().FontColor(accentColor);
                        foreach (var item in new[] { email, phone, location, website }.Where(v => !string.IsNullOrWhiteSpace(v)))
                        {
                            contacts.Item().Text(item!).FontSize(9).FontColor("#E2E8F0");
                        }
                    });

                    var renderedSidebar = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var key in sectionOrder.Concat(new[] { "skills", "languages", "certifications", "education" }))
                    {
                        var norm = NormalizeSectionKey(key);
                        if (norm is not ("skills" or "languages" or "certifications" or "education") || !renderedSidebar.Add(norm))
                            continue;

                        if (norm == "education")
                            RenderSidebarEducation(sidebar, root, language, accentColor);
                        else if (norm == "skills")
                            RenderSidebarTagList(sidebar, root, ["skills"], GetLocalizedLabel("skills", language), accentColor);
                        else if (norm == "languages")
                            RenderSidebarTagList(sidebar, root, ["languages"], GetLocalizedLabel("languages", language), accentColor);
                        else if (norm == "certifications")
                            RenderSidebarTagList(sidebar, root, ["certifications", "courses"], GetLocalizedLabel("certifications", language), accentColor);
                    }
                });

            row.RelativeItem().PaddingVertical(4).Column(main =>
            {
                main.Spacing(8);
                main.Item().Text(fullName).FontSize(22).Bold().FontColor("#0F172A");
                if (!string.IsNullOrWhiteSpace(jobTitle))
                    main.Item().Text(jobTitle).FontSize(13).SemiBold().FontColor(accentColor);
                main.Item().LineHorizontal(1.2f).LineColor(accentColor);

                var renderedMain = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var key in sectionOrder.Concat(new[] { "summary", "experience", "projects", "additionalInfo" }))
                {
                    var norm = NormalizeSectionKey(key);
                    if (norm is not ("summary" or "experience" or "projects" or "additionalInfo") || !renderedMain.Add(norm))
                        continue;

                    RenderSectionByKey(main, root, norm, fallbackTitle, photoBytes, language, accentColor);
                }
            });
        });
    }

    private static readonly string[] DefaultSectionOrder =
    [
        "personalInfo",
        "summary",
        "experience",
        "education",
        "skills",
        "languages",
        "projects",
        "certifications",
        "additionalInfo"
    ];

    private static bool IsValidRasterImage(byte[] bytes)
    {
        if (bytes.Length >= 8 &&
            bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
            return true;

        if (bytes.Length >= 3 &&
            bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            return true;

        if (bytes.Length >= 12 &&
            bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46 &&
            bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50)
            return true;

        return false;
    }

    private static void RenderSidebarEducation(
        ColumnDescriptor sidebar,
        JsonElement root,
        string language,
        string accentColor)
    {
        var items = GetArrayProperty(root, "education");
        if (items.Count == 0) return;

        sidebar.Item().PaddingTop(4).Text(GetLocalizedLabel("education", language))
            .FontSize(9.5f).Bold().FontColor(accentColor);

        foreach (var item in items)
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var institution = GetStringProperty(item, "institution", "school", "university");
            var degree = GetStringProperty(item, "degree");
            var field = GetStringProperty(item, "fieldOfStudy", "field", "major");
            var subtitle = string.Join(" · ", new[] { degree, field }.Where(v => !string.IsNullOrWhiteSpace(v)));
            var dates = FormatDates(GetStringProperty(item, "startDate", "from"), GetStringProperty(item, "endDate", "to"), language, false);

            sidebar.Item().Column(block =>
            {
                block.Spacing(1);
                if (!string.IsNullOrWhiteSpace(institution))
                    block.Item().Text(institution).FontSize(9.5f).Bold().FontColor("#F8FAFC");
                if (!string.IsNullOrWhiteSpace(subtitle))
                    block.Item().Text(subtitle).FontSize(8.5f).FontColor("#CBD5E1");
                if (!string.IsNullOrWhiteSpace(dates))
                    block.Item().Text(dates).FontSize(8).FontColor("#94A3B8");
            });
        }
    }

    private static void RenderSidebarTagList(
        ColumnDescriptor sidebar,
        JsonElement root,
        string[] propertyNames,
        string title,
        string accentColor)
    {
        var values = ExtractTagList(root, propertyNames);
        if (values.Count == 0) return;

        sidebar.Item().PaddingTop(4).Text(title).FontSize(9.5f).Bold().FontColor(accentColor);
        sidebar.Item().Text(string.Join("  •  ", values)).FontSize(9).FontColor("#E2E8F0").LineHeight(1.3f);
    }

    private static string ResolveLanguage(string? language) =>
        language?.Trim().ToLowerInvariant() switch
        {
            "en" => "en",
            "pl" => "pl",
            _ => "uk"
        };

    private static string GetLocalizedLabel(string key, string language) =>
        (key, language) switch
        {
            ("defaultTitle", "en") => "Resume",
            ("defaultTitle", "pl") => "CV",
            ("defaultTitle", _) => "Резюме",

            ("contacts", "en") => "CONTACTS",
            ("contacts", "pl") => "KONTAKT",
            ("contacts", _) => "КОНТАКТИ",

            ("summary", "en") => "Summary",
            ("summary", "pl") => "Podsumowanie",
            ("summary", _) => "Про себе",

            ("experience", "en") => "Experience",
            ("experience", "pl") => "Doświadczenie",
            ("experience", _) => "Досвід роботи",

            ("present", "en") => "Present",
            ("present", "pl") => "obecnie",
            ("present", _) => "дотепер",

            ("education", "en") => "Education",
            ("education", "pl") => "Wykształcenie",
            ("education", _) => "Освіта",

            ("skills", "en") => "Skills",
            ("skills", "pl") => "Umiejętności",
            ("skills", _) => "Навички",

            ("languages", "en") => "Languages",
            ("languages", "pl") => "Języki",
            ("languages", _) => "Мови",

            ("projects", "en") => "Projects",
            ("projects", "pl") => "Projekty",
            ("projects", _) => "Проєкти",

            ("certifications", "en") => "Certifications",
            ("certifications", "pl") => "Certyfikaty",
            ("certifications", _) => "Сертифікати",

            ("additionalInfo", "en") => "Additional Information",
            ("additionalInfo", "pl") => "Dodatkowe informacje",
            ("additionalInfo", _) => "Додаткова інформація",

            _ => key
        };

    private static string NormalizeSectionKey(string key) =>
        key.Trim().ToLowerInvariant() switch
        {
            "personal" or "basics" or "personalinfo" => "personalInfo",
            "about" or "objective" or "summary" => "summary",
            "workexperience" or "work" or "experience" => "experience",
            "courses" or "certifications" => "certifications",
            "additional" or "additionalinfo" => "additionalInfo",
            _ => key.Trim()
        };

    private static void RenderSectionByKey(
        ColumnDescriptor column,
        JsonElement root,
        string sectionKey,
        string fallbackTitle,
        byte[]? photoBytes,
        string language,
        string accentColor)
    {
        switch (sectionKey.Trim().ToLowerInvariant())
        {
            case "personalinfo":
                RenderHeader(column, root, fallbackTitle, photoBytes, language, accentColor);
                break;
            case "summary":
                RenderSummary(column, root, language, accentColor);
                break;
            case "experience":
                RenderExperience(column, root, language, accentColor);
                break;
            case "education":
                RenderEducation(column, root, language, accentColor);
                break;
            case "skills":
                RenderTagListSection(column, root, ["skills"], GetLocalizedLabel("skills", language), accentColor);
                break;
            case "languages":
                RenderTagListSection(column, root, ["languages"], GetLocalizedLabel("languages", language), accentColor);
                break;
            case "projects":
                RenderProjects(column, root, language, accentColor);
                break;
            case "certifications":
                RenderCertifications(column, root, language, accentColor);
                break;
            case "additionalinfo":
                RenderAdditionalInfo(column, root, language, accentColor);
                break;
        }
    }

    private static void RenderHeader(
        ColumnDescriptor column,
        JsonElement root,
        string fallbackTitle,
        byte[]? photoBytes,
        string language,
        string accentColor)
    {
        var personal = GetObjectProperty(root, "personalInfo", "personal", "basics");
        var source = personal.ValueKind == JsonValueKind.Object ? personal : root;

        var fullName = GetStringProperty(source, "fullName", "name")
                       ?? (string.IsNullOrWhiteSpace(fallbackTitle) ? GetLocalizedLabel("defaultTitle", language) : fallbackTitle);
        var jobTitle = GetStringProperty(source, "jobTitle", "position", "headline");
        var email = GetStringProperty(source, "email");
        var phone = GetStringProperty(source, "phone", "phoneNumber");
        var location = GetStringProperty(source, "location", "city");
        var website = GetStringProperty(source, "website", "url", "linkedin");

        column.Item().Row(row =>
        {
            row.Spacing(14);

            if (photoBytes is { Length: > 0 })
            {
                row.ConstantItem(72).Height(72).Image(photoBytes).FitArea();
            }

            row.RelativeItem().Column(info =>
            {
                info.Spacing(3);
                info.Item().Text(fullName).FontSize(22).Bold().FontColor(accentColor);

                if (!string.IsNullOrWhiteSpace(jobTitle))
                    info.Item().Text(jobTitle).FontSize(13).SemiBold().FontColor("#374151");

                var contacts = new[] { email, phone, location, website }
                    .Where(v => !string.IsNullOrWhiteSpace(v))
                    .ToArray();

                if (contacts.Length > 0)
                    info.Item().Text(string.Join("  |  ", contacts)).FontSize(9.5f).FontColor("#4B5563");
            });
        });

        column.Item().PaddingVertical(2).LineHorizontal(1.2f).LineColor(accentColor);
    }

    private static void RenderSummary(
        ColumnDescriptor column,
        JsonElement root,
        string language,
        string accentColor)
    {
        var personal = GetObjectProperty(root, "personalInfo", "personal", "basics");
        var summary = GetStringProperty(root, "summary", "about", "objective")
                      ?? (personal.ValueKind == JsonValueKind.Object
                          ? GetStringProperty(personal, "summary", "about", "objective")
                          : null);

        if (string.IsNullOrWhiteSpace(summary))
            return;

        AddSectionHeader(column, GetLocalizedLabel("summary", language), accentColor);
        column.Item().PaddingTop(2).Text(summary).LineHeight(1.3f);
    }

    private static void RenderExperience(
        ColumnDescriptor column,
        JsonElement root,
        string language,
        string accentColor)
    {
        var items = GetArrayProperty(root, "experience", "workExperience", "work");
        if (items.Count == 0) return;

        AddSectionHeader(column, GetLocalizedLabel("experience", language), accentColor);

        foreach (var item in items)
        {
            if (item.ValueKind != JsonValueKind.Object) continue;

            var position = GetStringProperty(item, "position", "jobTitle", "role", "title");
            var company = GetStringProperty(item, "company", "organization", "employer");
            var heading = string.Join(" · ", new[] { position, company }.Where(v => !string.IsNullOrWhiteSpace(v)));

            var startDate = GetStringProperty(item, "startDate", "from");
            var isCurrent = GetBoolProperty(item, "isCurrent", "current");
            var endDate = isCurrent
                ? GetLocalizedLabel("present", language)
                : GetStringProperty(item, "endDate", "to");
            var location = GetStringProperty(item, "location");
            var description = GetStringProperty(item, "description", "summary");

            column.Item().PaddingTop(3).Column(block =>
            {
                block.Spacing(2);
                if (!string.IsNullOrWhiteSpace(heading))
                    block.Item().Text(heading).Bold().FontSize(11);

                var meta = string.Join("  |  ", new[] { FormatDates(startDate, endDate, language, isCurrent), location }
                    .Where(v => !string.IsNullOrWhiteSpace(v)));
                if (!string.IsNullOrWhiteSpace(meta))
                    block.Item().Text(meta).FontSize(9.5f).FontColor("#6B7280");

                if (!string.IsNullOrWhiteSpace(description))
                    block.Item().Text(description).LineHeight(1.25f);
            });
        }
    }

    private static void RenderEducation(
        ColumnDescriptor column,
        JsonElement root,
        string language,
        string accentColor)
    {
        var items = GetArrayProperty(root, "education");
        if (items.Count == 0) return;

        AddSectionHeader(column, GetLocalizedLabel("education", language), accentColor);

        foreach (var item in items)
        {
            if (item.ValueKind != JsonValueKind.Object) continue;

            var institution = GetStringProperty(item, "institution", "school", "university");
            var degree = GetStringProperty(item, "degree");
            var field = GetStringProperty(item, "fieldOfStudy", "field", "major");
            var subtitle = string.Join(" · ", new[] { degree, field }.Where(v => !string.IsNullOrWhiteSpace(v)));
            var dates = FormatDates(
                GetStringProperty(item, "startDate", "from"),
                GetStringProperty(item, "endDate", "to"),
                language,
                endIsLiteralLabel: false);

            column.Item().PaddingTop(3).Column(block =>
            {
                block.Spacing(2);
                if (!string.IsNullOrWhiteSpace(institution))
                    block.Item().Text(institution).Bold().FontSize(11);
                if (!string.IsNullOrWhiteSpace(subtitle))
                    block.Item().Text(subtitle);
                if (!string.IsNullOrWhiteSpace(dates))
                    block.Item().Text(dates).FontSize(9.5f).FontColor("#6B7280");
            });
        }
    }

    private static void RenderProjects(
        ColumnDescriptor column,
        JsonElement root,
        string language,
        string accentColor)
    {
        var items = GetArrayProperty(root, "projects");
        if (items.Count == 0) return;

        AddSectionHeader(column, GetLocalizedLabel("projects", language), accentColor);

        foreach (var item in items)
        {
            if (item.ValueKind != JsonValueKind.Object) continue;

            var name = GetStringProperty(item, "name", "title");
            var url = GetStringProperty(item, "url", "link");
            var description = GetStringProperty(item, "description");

            column.Item().PaddingTop(3).Column(block =>
            {
                block.Spacing(2);
                if (!string.IsNullOrWhiteSpace(name))
                    block.Item().Text(name).Bold().FontSize(11);
                if (!string.IsNullOrWhiteSpace(url))
                    block.Item().Text(url).FontSize(9.5f).FontColor(accentColor);
                if (!string.IsNullOrWhiteSpace(description))
                    block.Item().Text(description).LineHeight(1.25f);
            });
        }
    }

    private static void RenderCertifications(
        ColumnDescriptor column,
        JsonElement root,
        string language,
        string accentColor)
    {
        var items = GetArrayProperty(root, "certifications", "courses");
        if (items.Count == 0) return;

        AddSectionHeader(column, GetLocalizedLabel("certifications", language), accentColor);

        foreach (var item in items)
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                var val = item.GetString();
                if (!string.IsNullOrWhiteSpace(val))
                    column.Item().Text($"• {val}");
                continue;
            }

            if (item.ValueKind != JsonValueKind.Object) continue;

            var title = GetStringProperty(item, "name", "title");
            var issuer = GetStringProperty(item, "issuer", "organization");
            var rawDate = GetStringProperty(item, "date", "year");
            var date = FormatSingleDate(rawDate, language);
            var line = string.Join(" · ", new[] { title, issuer, date }.Where(v => !string.IsNullOrWhiteSpace(v)));

            if (!string.IsNullOrWhiteSpace(line))
                column.Item().Text($"• {line}");
        }
    }

    private static void RenderAdditionalInfo(
        ColumnDescriptor column,
        JsonElement root,
        string language,
        string accentColor)
    {
        var title = GetLocalizedLabel("additionalInfo", language);
        var text = GetStringProperty(root, "additionalInfo", "additional");
        if (!string.IsNullOrWhiteSpace(text))
        {
            AddSectionHeader(column, title, accentColor);
            column.Item().PaddingTop(2).Text(text).LineHeight(1.3f);
            return;
        }

        var items = GetArrayProperty(root, "additionalInfo", "additional");
        if (items.Count == 0) return;

        AddSectionHeader(column, title, accentColor);
        foreach (var item in items)
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                var val = item.GetString();
                if (!string.IsNullOrWhiteSpace(val))
                    column.Item().Text($"• {val}");
            }
        }
    }

    private static List<string> ExtractTagList(JsonElement root, params string[] propertyNames)
    {
        var items = GetArrayProperty(root, propertyNames);
        var values = new List<string>();
        foreach (var item in items)
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                var str = item.GetString();
                if (!string.IsNullOrWhiteSpace(str))
                    values.Add(str.Trim());
            }
            else if (item.ValueKind == JsonValueKind.Object)
            {
                var name = GetStringProperty(item, "name", "title", "language", "skill");
                var level = GetStringProperty(item, "level", "proficiency");
                if (!string.IsNullOrWhiteSpace(name))
                    values.Add(string.IsNullOrWhiteSpace(level) ? name : $"{name} ({level})");
            }
        }
        return values;
    }

    private static void RenderTagListSection(
        ColumnDescriptor column,
        JsonElement root,
        string[] propertyNames,
        string title,
        string accentColor)
    {
        var values = ExtractTagList(root, propertyNames);
        if (values.Count == 0) return;

        AddSectionHeader(column, title, accentColor);
        column.Item().Text(string.Join("  •  ", values)).LineHeight(1.3f);
    }

    private static void AddSectionHeader(ColumnDescriptor column, string title, string accentColor)
    {
        column.Item().PaddingTop(8).Column(header =>
        {
            header.Spacing(2);
            header.Item().Text(title.ToUpperInvariant()).FontSize(12).Bold().FontColor(accentColor);
            header.Item().LineHorizontal(0.75f).LineColor("#D1D5DB");
        });
    }

    private static string ResolveFontFamily(string? fontFamily)
    {
        var isSerif = !string.IsNullOrWhiteSpace(fontFamily) && SerifFonts.Contains(fontFamily.Trim());

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return isSerif ? "Georgia" : "Arial";

        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            return isSerif ? "Georgia" : "Helvetica Neue";

        return isSerif ? "DejaVu Serif" : "DejaVu Sans";
    }

    private static string ResolveAccentColor(string? colorScheme)
    {
        if (string.IsNullOrWhiteSpace(colorScheme))
            return "#2563EB";

        var trimmed = colorScheme.Trim();
        if (trimmed.StartsWith('#') && (trimmed.Length == 7 || trimmed.Length == 9))
            return trimmed;

        if (ResumeCustomizationValidator.SupportedColorHexMap.TryGetValue(trimmed, out var hex))
            return hex;

        return trimmed.ToLowerInvariant() switch
        {
            "green" => "#059669",
            "purple" => "#6D28D9",
            "red" => "#9F1239",
            "dark" => "#0F172A",
            _ => "#2563EB"
        };
    }

    private static IReadOnlyList<string> ResolveBlocksOrder(string? blocksOrder)
    {
        if (string.IsNullOrWhiteSpace(blocksOrder))
            return [];

        var trimmed = blocksOrder.Trim();
        if (trimmed.StartsWith('['))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<List<string>>(trimmed);
                if (parsed is not null)
                    return parsed.Where(s => !string.IsNullOrWhiteSpace(s)).ToArray();
            }
            catch
            {
                // Fallback to comma-separated parsing
            }
        }

        return trimmed.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private static JsonElement GetObjectProperty(JsonElement element, params string[] names)
    {
        foreach (var prop in element.EnumerateObject())
        {
            if (names.Any(n => string.Equals(prop.Name, n, StringComparison.OrdinalIgnoreCase)) &&
                prop.Value.ValueKind == JsonValueKind.Object)
            {
                return prop.Value;
            }
        }

        return default;
    }

    private static IReadOnlyList<JsonElement> GetArrayProperty(JsonElement element, params string[] names)
    {
        foreach (var prop in element.EnumerateObject())
        {
            if (names.Any(n => string.Equals(prop.Name, n, StringComparison.OrdinalIgnoreCase)) &&
                prop.Value.ValueKind == JsonValueKind.Array)
            {
                return prop.Value.EnumerateArray().ToArray();
            }
        }

        return Array.Empty<JsonElement>();
    }

    private static string? GetStringProperty(JsonElement element, params string[] names)
    {
        if (element.ValueKind != JsonValueKind.Object)
            return null;

        foreach (var prop in element.EnumerateObject())
        {
            if (names.Any(n => string.Equals(prop.Name, n, StringComparison.OrdinalIgnoreCase)) &&
                prop.Value.ValueKind == JsonValueKind.String)
            {
                var value = prop.Value.GetString();
                if (!string.IsNullOrWhiteSpace(value))
                    return value.Trim();
            }
        }

        return null;
    }

    private static bool GetBoolProperty(JsonElement element, params string[] names)
    {
        if (element.ValueKind != JsonValueKind.Object)
            return false;

        foreach (var prop in element.EnumerateObject())
        {
            if (names.Any(n => string.Equals(prop.Name, n, StringComparison.OrdinalIgnoreCase)))
            {
                if (prop.Value.ValueKind == JsonValueKind.True) return true;
                if (prop.Value.ValueKind == JsonValueKind.False) return false;
            }
        }

        return false;
    }

    private static string FormatDates(string? start, string? end, string language, bool endIsLiteralLabel)
    {
        var formattedStart = FormatSingleDate(start, language);
        var formattedEnd = endIsLiteralLabel ? end : FormatSingleDate(end, language);
        return string.Join(" – ", new[] { formattedStart, formattedEnd }.Where(value => !string.IsNullOrWhiteSpace(value)));
    }

    private static string? FormatSingleDate(string? rawDate, string language)
    {
        if (string.IsNullOrWhiteSpace(rawDate))
            return null;

        var trimmed = rawDate.Trim();

        if (DateTime.TryParseExact(trimmed, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var ym))
        {
            return language switch
            {
                "en" => ym.ToString("MMM yyyy", CultureInfo.GetCultureInfo("en-US")),
                "pl" => ym.ToString("MM.yyyy", CultureInfo.GetCultureInfo("pl-PL")),
                _ => ym.ToString("MM.yyyy", CultureInfo.GetCultureInfo("uk-UA"))
            };
        }

        if (DateTime.TryParseExact(trimmed, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var ymd))
        {
            return language switch
            {
                "en" => ymd.ToString("MMM d, yyyy", CultureInfo.GetCultureInfo("en-US")),
                "pl" => ymd.ToString("dd.MM.yyyy", CultureInfo.GetCultureInfo("pl-PL")),
                _ => ymd.ToString("dd.MM.yyyy", CultureInfo.GetCultureInfo("uk-UA"))
            };
        }

        return trimmed;
    }
}
