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

    private readonly record struct ColorPalette(string Accent, string AccentSoft, string HeaderText);

    private static readonly Dictionary<string, ColorPalette> NamedPalettes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["blue"] = new("#2563EB", "#EFF6FF", "#1E3A8A"),
        ["slate"] = new("#0F172A", "#F1F5F9", "#0F172A"),
        ["dark"] = new("#0F172A", "#F1F5F9", "#0F172A"),
        ["emerald"] = new("#059669", "#ECFDF5", "#065F46"),
        ["green"] = new("#059669", "#ECFDF5", "#065F46"),
        ["teal"] = new("#0D9488", "#F0FDFA", "#115E59"),
        ["navy"] = new("#3730A3", "#EEF2FF", "#1E1B4B"),
        ["amber"] = new("#B45309", "#FFFBEB", "#78350F"),
        ["burgundy"] = new("#9F1239", "#FFF1F2", "#881337"),
        ["red"] = new("#9F1239", "#FFF1F2", "#881337"),
        ["violet"] = new("#6D28D9", "#F5F3FF", "#4C1D95"),
        ["purple"] = new("#6D28D9", "#F5F3FF", "#4C1D95")
    };

    private static readonly HashSet<string> SerifFonts = new(StringComparer.OrdinalIgnoreCase)
    {
        "Georgia",
        "Playfair Display",
        "Lora",
        "Merriweather",
        "Times New Roman"
    };

    private static readonly string[] DefaultBodySectionOrder =
    [
        "summary",
        "experience",
        "education",
        "skills",
        "languages",
        "projects",
        "certifications",
        "additionalInfo"
    ];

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
        var palette = ResolveColorPalette(snapshot.ColorScheme);
        var fontFamily = ResolveFontFamily(snapshot.FontFamily);
        var sectionOrder = ResolveBlocksOrder(snapshot.BlocksOrder);
        var isTwoColumn = snapshot.TemplateId == ModernTwoColumnTemplateId;

        return Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(isTwoColumn ? 0 : 34);
            page.DefaultTextStyle(style => style
                .FontFamily(fontFamily)
                .FontSize(10f)
                .FontColor("#334155"));

            if (isTwoColumn)
            {
                RenderTwoColumnPage(page, root, snapshot.Title, photoBytes, language, palette, sectionOrder);
            }
            else
            {
                RenderSingleColumnPage(page, root, snapshot.Title, photoBytes, language, palette, sectionOrder);
                page.Footer().AlignCenter().Text(text =>
                {
                    text.DefaultTextStyle(s => s.FontSize(8.5f).FontColor("#64748B"));
                    text.CurrentPageNumber();
                    text.Span(" / ");
                    text.TotalPages();
                });
            }
        })).GeneratePdf();
    }

    private static void RenderSingleColumnPage(
        PageDescriptor page,
        JsonElement root,
        string fallbackTitle,
        byte[]? photoBytes,
        string language,
        ColorPalette palette,
        IReadOnlyList<string> sectionOrder)
    {
        page.Content().Column(column =>
        {
            column.Spacing(10);

            // Шапка (Ім'я, посада, контакти зліва + кругле фото справа) завжди зверху
            RenderClassicHeader(column, root, fallbackTitle, photoBytes, language, palette);

            var rendered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var rawKey in sectionOrder)
            {
                var normalized = NormalizeBodySectionKey(rawKey);
                if (rendered.Add(normalized))
                    RenderClassicSectionByKey(column, root, normalized, language, palette);
            }

            foreach (var defaultKey in DefaultBodySectionOrder)
            {
                if (rendered.Add(defaultKey))
                    RenderClassicSectionByKey(column, root, defaultKey, language, palette);
            }
        });
    }

    private static void RenderTwoColumnPage(
        PageDescriptor page,
        JsonElement root,
        string fallbackTitle,
        byte[]? photoBytes,
        string language,
        ColorPalette palette,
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
            row.ConstantItem(192)
                .Background("#0F172A")
                .Column(sidebarWrapper =>
                {
                    sidebarWrapper.Item().Height(3).Background(palette.Accent);
                    sidebarWrapper.Item().Padding(18).Column(sidebar =>
                    {
                        sidebar.Spacing(12);

                        sidebar.Item().AlignCenter().Element(container =>
                        {
                            if (photoBytes is { Length: > 0 })
                            {
                                container
                                    .Width(80)
                                    .Height(80)
                                    .CornerRadius(10)
                                    .Border(1.5f, palette.Accent)
                                    .Image(photoBytes)
                                    .FitArea();
                            }
                            else
                            {
                                var initials = BuildInitials(fullName);
                                container
                                    .Width(76)
                                    .Height(76)
                                    .CornerRadius(10)
                                    .Background("#1E293B")
                                    .Border(1.5f, palette.Accent)
                                    .AlignCenter()
                                    .AlignMiddle()
                                    .Text(initials)
                                    .FontSize(18)
                                    .Bold()
                                    .FontColor("#FFFFFF");
                            }
                        });

                        var contactsList = new[] { email, phone, location, website }
                            .Where(v => !string.IsNullOrWhiteSpace(v))
                            .ToArray();

                        if (contactsList.Length > 0)
                        {
                            sidebar.Item().Column(contacts =>
                            {
                                contacts.Spacing(3);
                                contacts.Item().Text(GetLocalizedLabel("contacts", language).ToUpperInvariant())
                                    .FontSize(8.5f).Bold().FontColor(palette.Accent);
                                foreach (var item in contactsList)
                                {
                                    contacts.Item().Text(item!).FontSize(8.5f).FontColor("#CBD5E1");
                                }
                            });
                        }

                        var renderedSidebar = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (var rawKey in sectionOrder.Concat(new[] { "skills", "education", "languages", "certifications" }))
                        {
                            var norm = NormalizeBodySectionKey(rawKey);
                            if (norm is not ("skills" or "education" or "languages" or "certifications") || !renderedSidebar.Add(norm))
                                continue;

                            if (norm == "education")
                                RenderSidebarEducation(sidebar, root, language, palette);
                            else if (norm == "skills")
                                RenderSidebarTagList(sidebar, root, ["skills"], GetLocalizedLabel("skills", language), palette);
                            else if (norm == "languages")
                                RenderSidebarTagList(sidebar, root, ["languages"], GetLocalizedLabel("languages", language), palette);
                            else if (norm == "certifications")
                                RenderSidebarTagList(sidebar, root, ["certifications", "courses"], GetLocalizedLabel("certifications", language), palette);
                        }
                    });
                });

            row.RelativeItem().Padding(26).Column(main =>
            {
                main.Spacing(12);

                main.Item().Column(header =>
                {
                    header.Spacing(3);
                    header.Item().Text(fullName).FontSize(20).Bold().FontColor("#0F172A");
                    if (!string.IsNullOrWhiteSpace(jobTitle))
                        header.Item().Text(jobTitle.ToUpperInvariant()).FontSize(10).Bold().FontColor(palette.Accent);
                    header.Item().PaddingTop(4).Width(42).Height(3).CornerRadius(1.5f).Background(palette.Accent);
                    header.Item().PaddingTop(6).LineHorizontal(0.75f).LineColor("#E2E8F0");
                });

                var renderedMain = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var rawKey in sectionOrder.Concat(new[] { "summary", "experience", "projects", "additionalInfo" }))
                {
                    var norm = NormalizeBodySectionKey(rawKey);
                    if (norm is not ("summary" or "experience" or "projects" or "additionalInfo") || !renderedMain.Add(norm))
                        continue;

                    RenderTwoColumnMainSection(main, root, norm, language, palette);
                }
            });
        });
    }

    private static bool IsValidRasterImage(byte[] bytes)
    {
        if (bytes.Length < 8)
            return false;

        try
        {
            _ = QuestPDF.Infrastructure.Image.FromBinaryData(bytes);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void RenderClassicHeader(
        ColumnDescriptor column,
        JsonElement root,
        string fallbackTitle,
        byte[]? photoBytes,
        string language,
        ColorPalette palette)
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
            row.Spacing(16);

            row.RelativeItem().Column(info =>
            {
                info.Spacing(3);
                info.Item().Text(fullName).FontSize(22).Bold().FontColor(palette.HeaderText);

                if (!string.IsNullOrWhiteSpace(jobTitle))
                    info.Item().Text(jobTitle).FontSize(12).Medium().FontColor(palette.Accent);

                var contacts = new[] { email, phone, location, website }
                    .Where(v => !string.IsNullOrWhiteSpace(v))
                    .ToArray();

                if (contacts.Length > 0)
                {
                    info.Item().PaddingTop(5).Inlined(inlined =>
                    {
                        inlined.HorizontalSpacing(14);
                        inlined.VerticalSpacing(3);
                        foreach (var contact in contacts)
                        {
                            inlined.Item().Text(contact!).FontSize(9.5f).FontColor("#475569");
                        }
                    });
                }
            });

            if (photoBytes is { Length: > 0 })
            {
                row.ConstantItem(74)
                    .Height(74)
                    .CornerRadius(37)
                    .Border(2f, palette.Accent)
                    .Image(photoBytes)
                    .FitArea();
            }
        });

        column.Item().PaddingTop(6).PaddingBottom(2).LineHorizontal(1.5f).LineColor(palette.Accent);
    }

    private static void RenderClassicSectionByKey(
        ColumnDescriptor column,
        JsonElement root,
        string sectionKey,
        string language,
        ColorPalette palette)
    {
        switch (sectionKey.Trim().ToLowerInvariant())
        {
            case "summary":
                RenderSummary(column, root, language, palette, twoColumnStyle: false);
                break;
            case "experience":
                RenderExperience(column, root, language, palette, twoColumnStyle: false);
                break;
            case "education":
                RenderEducation(column, root, language, palette);
                break;
            case "skills":
                RenderTagListSection(column, root, ["skills"], GetLocalizedLabel("skills", language), palette);
                break;
            case "languages":
                RenderTagListSection(column, root, ["languages"], GetLocalizedLabel("languages", language), palette);
                break;
            case "projects":
                RenderProjects(column, root, language, palette, twoColumnStyle: false);
                break;
            case "certifications":
                RenderCertifications(column, root, language, palette, twoColumnStyle: false);
                break;
            case "additionalinfo":
                RenderAdditionalInfo(column, root, language, palette, twoColumnStyle: false);
                break;
        }
    }

    private static void RenderTwoColumnMainSection(
        ColumnDescriptor main,
        JsonElement root,
        string sectionKey,
        string language,
        ColorPalette palette)
    {
        switch (sectionKey.Trim().ToLowerInvariant())
        {
            case "summary":
                RenderSummary(main, root, language, palette, twoColumnStyle: true);
                break;
            case "experience":
                RenderExperience(main, root, language, palette, twoColumnStyle: true);
                break;
            case "projects":
                RenderProjects(main, root, language, palette, twoColumnStyle: true);
                break;
            case "additionalinfo":
                RenderAdditionalInfo(main, root, language, palette, twoColumnStyle: true);
                break;
        }
    }

    private static void RenderSummary(
        ColumnDescriptor column,
        JsonElement root,
        string language,
        ColorPalette palette,
        bool twoColumnStyle)
    {
        var personal = GetObjectProperty(root, "personalInfo", "personal", "basics");
        var summary = GetStringProperty(root, "summary", "about", "objective")
                      ?? (personal.ValueKind == JsonValueKind.Object
                          ? GetStringProperty(personal, "summary", "about", "objective")
                          : null);

        if (string.IsNullOrWhiteSpace(summary))
            return;

        if (twoColumnStyle)
        {
            AddTwoColumnMainHeader(column, GetLocalizedLabel("summary", language), palette);
            column.Item()
                .BorderLeft(2f)
                .BorderColor(palette.Accent)
                .PaddingLeft(10)
                .Text(summary)
                .FontSize(9.5f)
                .FontColor("#334155")
                .LineHeight(1.38f);
            return;
        }

        AddClassicSectionHeader(column, GetLocalizedLabel("summary", language), palette);
        column.Item().PaddingTop(2).Text(summary).FontSize(10f).FontColor("#334155").LineHeight(1.38f);
    }

    private static void RenderExperience(
        ColumnDescriptor column,
        JsonElement root,
        string language,
        ColorPalette palette,
        bool twoColumnStyle)
    {
        var items = GetArrayProperty(root, "experience", "workExperience", "work");
        if (items.Count == 0) return;

        if (twoColumnStyle)
            AddTwoColumnMainHeader(column, GetLocalizedLabel("experience", language), palette);
        else
            AddClassicSectionHeader(column, GetLocalizedLabel("experience", language), palette);

        foreach (var item in items)
        {
            if (item.ValueKind != JsonValueKind.Object) continue;

            var position = GetStringProperty(item, "position", "jobTitle", "role", "title");
            var company = GetStringProperty(item, "company", "organization", "employer");
            var startDate = GetStringProperty(item, "startDate", "from");
            var isCurrent = GetBoolProperty(item, "isCurrent", "current");
            var endDate = isCurrent
                ? GetLocalizedLabel("present", language)
                : GetStringProperty(item, "endDate", "to");
            var location = GetStringProperty(item, "location");
            var description = GetStringProperty(item, "description", "summary");
            var dateRange = FormatDates(startDate, endDate, language, isCurrent);

            column.Item().PaddingTop(twoColumnStyle ? 4 : 3).Column(block =>
            {
                block.Spacing(2);

                block.Item().Row(row =>
                {
                    row.Spacing(10);
                    row.RelativeItem().Column(left =>
                    {
                        left.Spacing(1);
                        if (!string.IsNullOrWhiteSpace(position))
                            left.Item().Text(position).FontSize(10.5f).Bold().FontColor("#0F172A");

                        var subLine = string.Join(" · ", new[] { company, location }.Where(v => !string.IsNullOrWhiteSpace(v)));
                        if (!string.IsNullOrWhiteSpace(subLine))
                        {
                            var companyText = left.Item().Text(subLine).FontSize(9.5f);
                            if (twoColumnStyle)
                                companyText.SemiBold().FontColor(palette.Accent);
                            else
                                companyText.Medium().FontColor("#475569");
                        }
                    });

                    if (!string.IsNullOrWhiteSpace(dateRange))
                    {
                        row.AutoItem().AlignRight().Element(dateBox =>
                        {
                            if (twoColumnStyle)
                            {
                                dateBox.Background("#F1F5F9")
                                    .CornerRadius(6)
                                    .PaddingHorizontal(7)
                                    .PaddingVertical(2)
                                    .Text(dateRange)
                                    .FontSize(8.5f)
                                    .Medium()
                                    .FontColor("#475569");
                            }
                            else
                            {
                                dateBox.Text(dateRange)
                                    .FontSize(9f)
                                    .FontColor("#64748B");
                            }
                        });
                    }
                });

                if (!string.IsNullOrWhiteSpace(description))
                    block.Item().PaddingTop(2).Text(description).FontSize(9.5f).FontColor("#334155").LineHeight(1.35f);
            });
        }
    }

    private static void RenderEducation(
        ColumnDescriptor column,
        JsonElement root,
        string language,
        ColorPalette palette)
    {
        var items = GetArrayProperty(root, "education");
        if (items.Count == 0) return;

        AddClassicSectionHeader(column, GetLocalizedLabel("education", language), palette);

        foreach (var item in items)
        {
            if (item.ValueKind != JsonValueKind.Object) continue;

            var institution = GetStringProperty(item, "institution", "school", "university");
            var degree = GetStringProperty(item, "degree");
            var field = GetStringProperty(item, "fieldOfStudy", "field", "major");
            var subtitle = string.Join(" • ", new[] { degree, field }.Where(v => !string.IsNullOrWhiteSpace(v)));
            var dates = FormatDates(
                GetStringProperty(item, "startDate", "from"),
                GetStringProperty(item, "endDate", "to"),
                language,
                endIsLiteralLabel: false);

            column.Item().PaddingTop(3).Row(row =>
            {
                row.Spacing(10);
                row.RelativeItem().Column(left =>
                {
                    left.Spacing(1);
                    if (!string.IsNullOrWhiteSpace(institution))
                        left.Item().Text(institution).FontSize(10.5f).Bold().FontColor("#0F172A");
                    if (!string.IsNullOrWhiteSpace(subtitle))
                        left.Item().Text(subtitle).FontSize(9.5f).FontColor("#475569");
                });

                if (!string.IsNullOrWhiteSpace(dates))
                    row.AutoItem().AlignRight().Text(dates).FontSize(9f).FontColor("#64748B");
            });
        }
    }

    private static void RenderTagListSection(
        ColumnDescriptor column,
        JsonElement root,
        string[] propertyNames,
        string title,
        ColorPalette palette)
    {
        var values = ExtractTagList(root, propertyNames);
        if (values.Count == 0) return;

        AddClassicSectionHeader(column, title, palette);
        column.Item().PaddingTop(3).Inlined(inlined =>
        {
            inlined.HorizontalSpacing(6);
            inlined.VerticalSpacing(5);
            foreach (var val in values)
            {
                inlined.Item()
                    .Background(palette.AccentSoft)
                    .CornerRadius(4)
                    .PaddingHorizontal(8)
                    .PaddingVertical(3)
                    .Text(val)
                    .FontSize(9f)
                    .Medium()
                    .FontColor(palette.HeaderText);
            }
        });
    }

    private static void RenderSidebarEducation(
        ColumnDescriptor sidebar,
        JsonElement root,
        string language,
        ColorPalette palette)
    {
        var items = GetArrayProperty(root, "education");
        if (items.Count == 0) return;

        sidebar.Item().PaddingTop(4).Text(GetLocalizedLabel("education", language).ToUpperInvariant())
            .FontSize(8.5f).Bold().FontColor(palette.Accent);

        foreach (var item in items)
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var institution = GetStringProperty(item, "institution", "school", "university");
            var degree = GetStringProperty(item, "degree");
            var field = GetStringProperty(item, "fieldOfStudy", "field", "major");
            var subtitle = string.Join(" • ", new[] { degree, field }.Where(v => !string.IsNullOrWhiteSpace(v)));
            var dates = FormatDates(GetStringProperty(item, "startDate", "from"), GetStringProperty(item, "endDate", "to"), language, false);

            sidebar.Item()
                .BorderLeft(1.5f)
                .BorderColor("#334155")
                .PaddingLeft(8)
                .Column(block =>
                {
                    block.Spacing(1);
                    if (!string.IsNullOrWhiteSpace(institution))
                        block.Item().Text(institution).FontSize(9.5f).Bold().FontColor("#F8FAFC");
                    if (!string.IsNullOrWhiteSpace(subtitle))
                        block.Item().Text(subtitle).FontSize(8.5f).FontColor("#CBD5E1");
                    if (!string.IsNullOrWhiteSpace(dates))
                        block.Item().Text(dates).FontSize(8f).FontColor("#94A3B8");
                });
        }
    }

    private static void RenderSidebarTagList(
        ColumnDescriptor sidebar,
        JsonElement root,
        string[] propertyNames,
        string title,
        ColorPalette palette)
    {
        var values = ExtractTagList(root, propertyNames);
        if (values.Count == 0) return;

        sidebar.Item().PaddingTop(4).Text(title.ToUpperInvariant()).FontSize(8.5f).Bold().FontColor(palette.Accent);
        sidebar.Item().Inlined(inlined =>
        {
            inlined.HorizontalSpacing(4);
            inlined.VerticalSpacing(4);
            foreach (var val in values)
            {
                inlined.Item()
                    .Background("#1E293B")
                    .Border(0.75f, "#334155")
                    .CornerRadius(4)
                    .PaddingHorizontal(7)
                    .PaddingVertical(3)
                    .Text(val)
                    .FontSize(8.5f)
                    .Medium()
                    .FontColor("#F1F5F9");
            }
        });
    }

    private static void RenderProjects(
        ColumnDescriptor column,
        JsonElement root,
        string language,
        ColorPalette palette,
        bool twoColumnStyle)
    {
        var items = GetArrayProperty(root, "projects");
        if (items.Count == 0) return;

        if (twoColumnStyle)
            AddTwoColumnMainHeader(column, GetLocalizedLabel("projects", language), palette);
        else
            AddClassicSectionHeader(column, GetLocalizedLabel("projects", language), palette);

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
                    block.Item().Text(name).Bold().FontSize(10.5f).FontColor("#0F172A");
                if (!string.IsNullOrWhiteSpace(url))
                    block.Item().Text(url).FontSize(9f).FontColor(palette.Accent);
                if (!string.IsNullOrWhiteSpace(description))
                    block.Item().Text(description).FontSize(9.5f).FontColor("#334155").LineHeight(1.3f);
            });
        }
    }

    private static void RenderCertifications(
        ColumnDescriptor column,
        JsonElement root,
        string language,
        ColorPalette palette,
        bool twoColumnStyle)
    {
        var items = GetArrayProperty(root, "certifications", "courses");
        if (items.Count == 0) return;

        if (twoColumnStyle)
            AddTwoColumnMainHeader(column, GetLocalizedLabel("certifications", language), palette);
        else
            AddClassicSectionHeader(column, GetLocalizedLabel("certifications", language), palette);

        foreach (var item in items)
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                var val = item.GetString();
                if (!string.IsNullOrWhiteSpace(val))
                    column.Item().Text($"• {val}").FontSize(9.5f).FontColor("#334155");
                continue;
            }

            if (item.ValueKind != JsonValueKind.Object) continue;

            var title = GetStringProperty(item, "name", "title");
            var issuer = GetStringProperty(item, "issuer", "organization");
            var rawDate = GetStringProperty(item, "date", "year");
            var date = FormatSingleDate(rawDate, language);
            var line = string.Join(" · ", new[] { title, issuer, date }.Where(v => !string.IsNullOrWhiteSpace(v)));

            if (!string.IsNullOrWhiteSpace(line))
                column.Item().Text($"• {line}").FontSize(9.5f).FontColor("#334155");
        }
    }

    private static void RenderAdditionalInfo(
        ColumnDescriptor column,
        JsonElement root,
        string language,
        ColorPalette palette,
        bool twoColumnStyle)
    {
        var title = GetLocalizedLabel("additionalInfo", language);
        var text = GetStringProperty(root, "additionalInfo", "additional");
        if (!string.IsNullOrWhiteSpace(text))
        {
            if (twoColumnStyle)
                AddTwoColumnMainHeader(column, title, palette);
            else
                AddClassicSectionHeader(column, title, palette);
            column.Item().PaddingTop(2).Text(text).FontSize(9.5f).FontColor("#334155").LineHeight(1.35f);
            return;
        }

        var items = GetArrayProperty(root, "additionalInfo", "additional");
        if (items.Count == 0) return;

        if (twoColumnStyle)
            AddTwoColumnMainHeader(column, title, palette);
        else
            AddClassicSectionHeader(column, title, palette);

        foreach (var item in items)
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                var val = item.GetString();
                if (!string.IsNullOrWhiteSpace(val))
                    column.Item().Text($"• {val}").FontSize(9.5f).FontColor("#334155");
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

    private static void AddClassicSectionHeader(ColumnDescriptor column, string title, ColorPalette palette)
    {
        column.Item().PaddingTop(6).Column(header =>
        {
            header.Spacing(2.5f);
            header.Item().Text(title.ToUpperInvariant()).FontSize(9.5f).Bold().FontColor(palette.Accent);
            header.Item().LineHorizontal(0.85f).LineColor(palette.Accent);
        });
    }

    private static void AddTwoColumnMainHeader(ColumnDescriptor column, string title, ColorPalette palette)
    {
        column.Item().PaddingTop(4).Row(row =>
        {
            row.Spacing(6);
            row.AutoItem().AlignMiddle().Width(6).Height(6).CornerRadius(3).Background(palette.Accent);
            row.RelativeItem().Text(title.ToUpperInvariant()).FontSize(9.5f).Bold().FontColor("#0F172A");
        });
    }

    private static string BuildInitials(string fullName)
    {
        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return "CV";
        var chars = parts.Take(2).Select(p => char.ToUpperInvariant(p[0])).ToArray();
        return chars.Length > 0 ? new string(chars) : "CV";
    }

    private static string NormalizeBodySectionKey(string key) =>
        key.Trim().ToLowerInvariant() switch
        {
            "personal" or "basics" or "personalinfo" or "about" or "objective" or "profile" or "summary" => "summary",
            "workexperience" or "work" or "employment" or "experience" => "experience",
            "studies" or "schooling" or "education" => "education",
            "courses" or "certificates" or "certifications" => "certifications",
            "additional" or "additionalinformation" or "additionalinfo" => "additionalInfo",
            _ => key.Trim()
        };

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

            ("contacts", "en") => "Contacts",
            ("contacts", "pl") => "Kontakt",
            ("contacts", _) => "Контакти",

            ("summary", "en") => "Summary",
            ("summary", "pl") => "Podsumowanie",
            ("summary", _) => "Про себе",

            ("experience", "en") => "Experience",
            ("experience", "pl") => "Doświadczenie",
            ("experience", _) => "Досвід роботи",

            ("present", "en") => "Present",
            ("present", "pl") => "Obecnie",
            ("present", _) => "Дотепер",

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

    private static string ResolveFontFamily(string? fontFamily)
    {
        var isSerif = !string.IsNullOrWhiteSpace(fontFamily) && SerifFonts.Contains(fontFamily.Trim());

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return isSerif ? "Georgia" : "Arial";

        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            return isSerif ? "Georgia" : "Helvetica Neue";

        return isSerif ? "DejaVu Serif" : "DejaVu Sans";
    }

    private static ColorPalette ResolveColorPalette(string? colorScheme)
    {
        if (string.IsNullOrWhiteSpace(colorScheme))
            return NamedPalettes["blue"];

        var trimmed = colorScheme.Trim();
        if (NamedPalettes.TryGetValue(trimmed, out var palette))
            return palette;

        foreach (var entry in NamedPalettes.Values)
        {
            if (string.Equals(entry.Accent, trimmed, StringComparison.OrdinalIgnoreCase))
                return entry;
        }

        if (trimmed.StartsWith('#') && (trimmed.Length == 7 || trimmed.Length == 9))
            return new ColorPalette(trimmed, "#EFF6FF", trimmed);

        return NamedPalettes["blue"];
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
        return string.Join(" — ", new[] { formattedStart, formattedEnd }.Where(value => !string.IsNullOrWhiteSpace(value)));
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
