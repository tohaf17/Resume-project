using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using HtmlToOpenXml;
using Microsoft.Extensions.Configuration;
using ResumeMaker.Application.DTOs.Export;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Domain.Entities;

namespace ResumeMaker.Infrastructure.Services;

public sealed class DocxResumeGenerator : IResumeDocumentGenerator
{
    public static readonly Guid ModernTwoColumnTemplateId =
        Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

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

    private static readonly HashSet<string> SidebarSectionKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "skills",
        "education",
        "languages",
        "certifications"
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

    private readonly string _frontendBaseUrl;

    public DocxResumeGenerator(IConfiguration configuration)
    {
        _frontendBaseUrl = (configuration["Frontend:BaseUrl"]
                            ?? configuration["FrontendUrl"]
                            ?? "http://localhost:3000").TrimEnd('/');
    }

    public ExportFormat Format => ExportFormat.Docx;

    public async Task<byte[]> GenerateAsync(
        ExportSnapshot snapshot,
        Stream? photoStream,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        cancellationToken.ThrowIfCancellationRequested();

        string? photoDataUrl = null;
        if (photoStream is not null)
        {
            await using var ms = new MemoryStream();
            await photoStream.CopyToAsync(ms, cancellationToken);
            if (ms.Length > 0)
            {
                var bytes = ms.ToArray();
                var mimeType = DetectOpenXmlSupportedImageMimeType(bytes);
                if (mimeType is not null)
                    photoDataUrl = $"data:{mimeType};base64,{Convert.ToBase64String(bytes)}";
            }
        }

        var resolvedFont = ResolveWordFontName(snapshot.FontFamily);
        var wordHtml = BuildStructuredHtml(snapshot, photoDataUrl, resolvedFont);

        using var outputStream = new MemoryStream();
        using (var wordDoc = WordprocessingDocument.Create(
                   outputStream,
                   WordprocessingDocumentType.Document,
                   autoSave: true))
        {
            var mainPart = wordDoc.AddMainDocumentPart();

            // Явно визначаємо DocDefaults і стиль Normal, щоб Word не використовував Times New Roman
            var stylesPart = mainPart.AddNewPart<StyleDefinitionsPart>();
            stylesPart.Styles = new Styles(
                new DocDefaults(
                    new RunPropertiesDefault(
                        new RunPropertiesBaseStyle(
                            new RunFonts
                            {
                                Ascii = resolvedFont,
                                HighAnsi = resolvedFont,
                                ComplexScript = resolvedFont
                            },
                            new FontSize { Val = "20" },
                            new FontSizeComplexScript { Val = "20" }
                        )
                    ),
                    new ParagraphPropertiesDefault(
                        new ParagraphPropertiesBaseStyle(
                            new SpacingBetweenLines { After = "40", Line = "250", LineRule = LineSpacingRuleValues.Auto }
                        )
                    )
                ),
                new Style(
                    new StyleName { Val = "Normal" },
                    new PrimaryStyle(),
                    new StyleRunProperties(
                        new RunFonts
                        {
                            Ascii = resolvedFont,
                            HighAnsi = resolvedFont,
                            ComplexScript = resolvedFont
                        },
                        new FontSize { Val = "20" },
                        new FontSizeComplexScript { Val = "20" }
                    )
                )
                {
                    Type = StyleValues.Paragraph,
                    StyleId = "Normal",
                    Default = true
                }
            );
            stylesPart.Styles.Save();

            var body = new Body();
            mainPart.Document = new Document(body);

            if (!string.IsNullOrWhiteSpace(wordHtml))
            {
                var converter = new HtmlConverter(mainPart);
                await converter.ParseBody(wordHtml, cancellationToken);
            }

            // Пост-обробка таблиць у Word: прибираємо рамки та оформлюємо двоколонковий Pro-макет
            foreach (var table in body.Descendants<Table>())
            {
                var tblPr = table.GetFirstChild<TableProperties>() ?? table.PrependChild(new TableProperties());
                tblPr.TableBorders = new TableBorders(
                    new TopBorder { Val = BorderValues.None },
                    new BottomBorder { Val = BorderValues.None },
                    new LeftBorder { Val = BorderValues.None },
                    new RightBorder { Val = BorderValues.None },
                    new InsideHorizontalBorder { Val = BorderValues.None },
                    new InsideVerticalBorder { Val = BorderValues.None }
                );

                var firstRow = table.Elements<TableRow>().FirstOrDefault();
                var cells = firstRow?.Elements<TableCell>().ToList();
                if (firstRow is not null && cells is { Count: 2 })
                {
                    var leftShading = cells[0].TableCellProperties?.Shading;
                    var hasDarkSidebar = leftShading?.Fill?.Value is { Length: 6 } fill
                        && !fill.Equals("FFFFFF", StringComparison.OrdinalIgnoreCase)
                        && !fill.Equals("auto", StringComparison.OrdinalIgnoreCase);

                    if (hasDarkSidebar)
                    {
                        var trPr = firstRow.GetFirstChild<TableRowProperties>() ?? firstRow.PrependChild(new TableRowProperties());
                        trPr.AppendChild(new TableRowHeight
                        {
                            Val = 14600,
                            HeightType = HeightRuleValues.AtLeast
                        });

                        var leftProps = cells[0].TableCellProperties ?? cells[0].PrependChild(new TableCellProperties());
                        leftProps.TableCellMargin = new TableCellMargin(
                            new TopMargin { Width = "320", Type = TableWidthUnitValues.Dxa },
                            new BottomMargin { Width = "320", Type = TableWidthUnitValues.Dxa },
                            new LeftMargin { Width = "260", Type = TableWidthUnitValues.Dxa },
                            new RightMargin { Width = "260", Type = TableWidthUnitValues.Dxa }
                        );

                        var rightProps = cells[1].TableCellProperties ?? cells[1].PrependChild(new TableCellProperties());
                        rightProps.TableCellMargin = new TableCellMargin(
                            new TopMargin { Width = "280", Type = TableWidthUnitValues.Dxa },
                            new BottomMargin { Width = "280", Type = TableWidthUnitValues.Dxa },
                            new LeftMargin { Width = "340", Type = TableWidthUnitValues.Dxa },
                            new RightMargin { Width = "160", Type = TableWidthUnitValues.Dxa }
                        );
                    }
                }
            }

            while (body.LastChild is Paragraph lastP
                && string.IsNullOrWhiteSpace(lastP.InnerText)
                && !lastP.Descendants<Drawing>().Any())
            {
                lastP.Remove();
            }

            if (body.LastChild is Table)
            {
                body.AppendChild(new Paragraph(
                    new ParagraphProperties(
                        new SpacingBetweenLines
                        {
                            Before = "0",
                            After = "0",
                            Line = "24",
                            LineRule = LineSpacingRuleValues.Exact
                        },
                        new ParagraphMarkRunProperties(new FontSize { Val = "2" })
                    )
                ));
            }

            body.AppendChild(new SectionProperties(
                new PageSize
                {
                    Width = 11906,
                    Height = 16838
                },
                new PageMargin
                {
                    Top = 420,
                    Bottom = 420,
                    Left = 560,
                    Right = 560
                }));

            mainPart.Document.Save();
        }

        return outputStream.ToArray();
    }

    private static string BuildStructuredHtml(ExportSnapshot snapshot, string? photoDataUrl, string resolvedFont)
    {
        var language = ResolveLanguage(snapshot.Language);
        var palette = ResolveColorPalette(snapshot.ColorScheme);
        var isTwoColumn = snapshot.TemplateId == ModernTwoColumnTemplateId;

        var rawJson = string.IsNullOrWhiteSpace(snapshot.ContentJson) ? "{}" : snapshot.ContentJson;
        JsonElement root = default;
        var hasRoot = false;
        JsonDocument? parsedDoc = null;

        try
        {
            parsedDoc = JsonDocument.Parse(rawJson);
            if (parsedDoc.RootElement.ValueKind == JsonValueKind.Object)
            {
                root = parsedDoc.RootElement;
                hasRoot = true;
            }
        }
        catch (JsonException)
        {
            // Ігноруємо невалідний JSON контенту
        }

        using (parsedDoc)
        {
            var orderedBodyKeys = BuildOrderedBodyKeys(snapshot.BlocksOrder, hasRoot ? root : default, hasRoot);

            var personal = hasRoot ? GetObjectProperty(root, "personalInfo", "personal", "basics") : default;
            var source = hasRoot ? (personal.ValueKind == JsonValueKind.Object ? personal : root) : default;

            var fullName = (hasRoot ? GetStringProperty(source, "fullName", "name") : null)
                           ?? (!string.IsNullOrWhiteSpace(snapshot.Title) ? snapshot.Title.Trim() : GetLocalizedLabel("defaultTitle", language));
            var jobTitle = hasRoot ? GetStringProperty(source, "jobTitle", "position", "headline") : null;
            var email = hasRoot ? GetStringProperty(source, "email") : null;
            var phone = hasRoot ? GetStringProperty(source, "phone", "phoneNumber") : null;
            var location = hasRoot ? GetStringProperty(source, "location", "city") : null;
            var website = hasRoot ? GetStringProperty(source, "website", "url", "linkedin") : null;

            if (isTwoColumn)
            {
                var leftSb = new StringBuilder();
                if (!string.IsNullOrWhiteSpace(photoDataUrl))
                {
                    leftSb.Append($"<p style=\"text-align:center;\"><img src=\"{photoDataUrl}\" width=\"92\" height=\"92\" /></p>");
                }

                var contactsList = new[] { email, phone, location, website }
                    .Where(v => !string.IsNullOrWhiteSpace(v))
                    .ToArray();

                if (contactsList.Length > 0)
                {
                    leftSb.Append($"<p style=\"font-size:9pt;font-weight:bold;color:{palette.Accent};margin-top:8pt;\">{Encode(GetLocalizedLabel("contacts", language).ToUpperInvariant())}</p>");
                    foreach (var contact in contactsList)
                    {
                        leftSb.Append($"<p style=\"font-size:8.5pt;color:#E2E8F0;margin-bottom:2pt;\">{Encode(contact!)}</p>");
                    }
                }

                var rightSb = new StringBuilder();
                rightSb.Append($"<p style=\"font-size:19pt;font-weight:bold;color:#0F172A;margin-bottom:2pt;\">{Encode(fullName)}</p>");
                if (!string.IsNullOrWhiteSpace(jobTitle))
                {
                    rightSb.Append($"<p style=\"font-size:10.5pt;font-weight:bold;color:{palette.Accent};margin-bottom:8pt;\">{Encode(jobTitle.ToUpperInvariant())}</p>");
                }

                if (hasRoot)
                {
                    foreach (var key in orderedBodyKeys)
                    {
                        var inSidebar = SidebarSectionKeys.Contains(key);
                        var targetSb = inSidebar ? leftSb : rightSb;
                        AppendStructuredSection(targetSb, root, key, language, palette, isDarkSidebar: inSidebar, isTwoColumn: true);
                    }
                }

                return $"<table width=\"100%\" border=\"0\" cellpadding=\"0\" cellspacing=\"0\" style=\"font-family:{Encode(resolvedFont)};\">"
                    + $"<tr><td width=\"34%\" bgcolor=\"#0F172A\" style=\"background-color:#0F172A;color:#F8FAFC;vertical-align:top;\">{leftSb}</td>"
                    + $"<td width=\"66%\" style=\"background-color:#FFFFFF;color:#111827;vertical-align:top;\">{rightSb}</td></tr></table>";
            }

            // === Класичний одноколонковий макет ===
            var sb = new StringBuilder();
            sb.Append($"<div style=\"font-family:{Encode(resolvedFont)};color:#1E293B;\">");

            // Шапка (зліва Ім'я + Посада + Контакти, справа Фото)
            var leftCellWidth = !string.IsNullOrWhiteSpace(photoDataUrl) ? "78%" : "100%";
            sb.Append("<table width=\"100%\" border=\"0\" cellpadding=\"0\" cellspacing=\"0\"><tr>");
            sb.Append($"<td width=\"{leftCellWidth}\" style=\"vertical-align:top;\">");
            sb.Append($"<p style=\"font-size:20pt;font-weight:bold;color:{palette.HeaderText};margin-bottom:2pt;\">{Encode(fullName)}</p>");
            if (!string.IsNullOrWhiteSpace(jobTitle))
            {
                sb.Append($"<p style=\"font-size:11.5pt;font-weight:bold;color:{palette.Accent};margin-bottom:4pt;\">{Encode(jobTitle)}</p>");
            }

            var headerContacts = new[] { email, phone, location, website }
                .Where(v => !string.IsNullOrWhiteSpace(v))
                .Select(v => Encode(v!))
                .ToArray();

            if (headerContacts.Length > 0)
            {
                sb.Append($"<p style=\"font-size:9pt;color:#475569;margin-top:4pt;\">{string.Join("  |  ", headerContacts)}</p>");
            }
            sb.Append("</td>");

            if (!string.IsNullOrWhiteSpace(photoDataUrl))
            {
                sb.Append($"<td width=\"22%\" align=\"right\" style=\"vertical-align:top;text-align:right;\"><p style=\"text-align:right;\"><img src=\"{photoDataUrl}\" width=\"82\" height=\"82\" /></p></td>");
            }
            sb.Append("</tr></table>");

            sb.Append($"<p style=\"border-bottom:2px solid {palette.Accent};margin-top:4pt;margin-bottom:8pt;\">&nbsp;</p>");

            if (hasRoot)
            {
                foreach (var key in orderedBodyKeys)
                {
                    AppendStructuredSection(sb, root, key, language, palette, isDarkSidebar: false, isTwoColumn: false);
                }
            }

            sb.Append("</div>");
            return sb.ToString();
        }
    }

    private static List<string> BuildOrderedBodyKeys(string? rawBlocksOrder, JsonElement root, bool hasRoot)
    {
        var ordered = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(rawBlocksOrder))
        {
            IReadOnlyList<string>? parsedOrder = null;
            var trimmed = rawBlocksOrder.Trim();
            if (trimmed.StartsWith('['))
            {
                try
                {
                    parsedOrder = JsonSerializer.Deserialize<List<string>>(trimmed);
                }
                catch (JsonException)
                {
                    // Fallback до списку через кому
                }
            }

            parsedOrder ??= trimmed.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var key in parsedOrder)
            {
                var normalized = NormalizeBodySectionKey(key);
                if (!string.IsNullOrWhiteSpace(normalized) && seen.Add(normalized))
                    ordered.Add(normalized);
            }
        }

        foreach (var defKey in DefaultBodySectionOrder)
        {
            if (seen.Add(defKey))
                ordered.Add(defKey);
        }

        if (hasRoot)
        {
            foreach (var prop in root.EnumerateObject())
            {
                var normalized = NormalizeBodySectionKey(prop.Name);
                if (!string.IsNullOrWhiteSpace(normalized) && seen.Add(normalized))
                    ordered.Add(normalized);
            }
        }

        return ordered;
    }

    private static void AppendStructuredSection(
        StringBuilder sb,
        JsonElement root,
        string sectionKey,
        string language,
        ColorPalette palette,
        bool isDarkSidebar,
        bool isTwoColumn)
    {
        switch (sectionKey.Trim().ToLowerInvariant())
        {
            case "summary":
                AppendSummarySection(sb, root, language, palette);
                break;
            case "experience":
                AppendExperienceSection(sb, root, language, palette, isTwoColumn);
                break;
            case "education":
                AppendEducationSection(sb, root, language, palette, isDarkSidebar, isTwoColumn);
                break;
            case "skills":
                AppendTagsSection(sb, root, ["skills"], GetLocalizedLabel("skills", language), palette, isDarkSidebar);
                break;
            case "languages":
                AppendTagsSection(sb, root, ["languages"], GetLocalizedLabel("languages", language), palette, isDarkSidebar);
                break;
            case "projects":
                AppendProjectsSection(sb, root, language, palette);
                break;
            case "certifications":
                AppendCertificationsSection(sb, root, language, palette, isDarkSidebar);
                break;
            case "additionalinfo":
                AppendAdditionalInfoSection(sb, root, language, palette);
                break;
            default:
                AppendCustomSection(sb, root, sectionKey, language, palette, isDarkSidebar);
                break;
        }
    }

    private static void AppendSectionTitle(StringBuilder sb, string title, ColorPalette palette, bool isDarkSidebar)
    {
        var color = isDarkSidebar ? palette.Accent : palette.Accent;
        if (isDarkSidebar)
        {
            sb.Append($"<p style=\"font-size:9.5pt;font-weight:bold;color:{color};margin-top:10pt;margin-bottom:4pt;\">{Encode(title.ToUpperInvariant())}</p>");
        }
        else
        {
            sb.Append($"<p style=\"font-size:10pt;font-weight:bold;color:{color};border-bottom:1px solid {color};margin-top:10pt;margin-bottom:4pt;padding-bottom:2pt;\">{Encode(title.ToUpperInvariant())}</p>");
        }
    }

    private static void AppendSummarySection(StringBuilder sb, JsonElement root, string language, ColorPalette palette)
    {
        var personal = GetObjectProperty(root, "personalInfo", "personal", "basics");
        var summary = GetStringProperty(root, "summary", "about", "objective")
                      ?? (personal.ValueKind == JsonValueKind.Object
                          ? GetStringProperty(personal, "summary", "about", "objective")
                          : null);

        if (string.IsNullOrWhiteSpace(summary))
            return;

        AppendSectionTitle(sb, GetLocalizedLabel("summary", language), palette, isDarkSidebar: false);
        sb.Append($"<p style=\"font-size:9.5pt;color:#334155;margin-top:3pt;\">{EncodeMultiline(summary)}</p>");
    }

    private static void AppendExperienceSection(
        StringBuilder sb,
        JsonElement root,
        string language,
        ColorPalette palette,
        bool isTwoColumn)
    {
        var items = GetArrayProperty(root, "experience", "workExperience", "work");
        if (items.Count == 0) return;

        AppendSectionTitle(sb, GetLocalizedLabel("experience", language), palette, isDarkSidebar: false);

        foreach (var item in items)
        {
            if (item.ValueKind != JsonValueKind.Object) continue;

            var position = GetStringProperty(item, "position", "jobTitle", "role", "title");
            var company = GetStringProperty(item, "company", "organization", "employer");
            var location = GetStringProperty(item, "location");
            var startDate = GetStringProperty(item, "startDate", "from");
            var isCurrent = GetBoolProperty(item, "isCurrent", "current");
            var endDate = isCurrent
                ? GetLocalizedLabel("present", language)
                : GetStringProperty(item, "endDate", "to");
            var description = GetStringProperty(item, "description", "summary");
            var dateRange = FormatDates(startDate, endDate, language, isCurrent);
            var companyMeta = string.Join(" · ", new[] { company, location }.Where(v => !string.IsNullOrWhiteSpace(v)));

            if (isTwoColumn)
            {
                if (!string.IsNullOrWhiteSpace(position) || !string.IsNullOrWhiteSpace(dateRange))
                {
                    var dateHtml = !string.IsNullOrWhiteSpace(dateRange)
                        ? $" &nbsp;<span style=\"font-size:8.5pt;color:#64748B;\">({Encode(dateRange)})</span>"
                        : string.Empty;
                    sb.Append($"<p style=\"font-size:10pt;font-weight:bold;color:#0F172A;margin-top:5pt;margin-bottom:1pt;\">{Encode(position ?? string.Empty)}{dateHtml}</p>");
                }
                if (!string.IsNullOrWhiteSpace(companyMeta))
                    sb.Append($"<p style=\"font-size:9pt;font-weight:bold;color:{palette.Accent};margin-bottom:2pt;\">{Encode(companyMeta)}</p>");
            }
            else
            {
                sb.Append("<table width=\"100%\" border=\"0\" cellpadding=\"0\" cellspacing=\"0\" style=\"margin-top:4pt;\"><tr>");
                sb.Append("<td width=\"72%\" style=\"vertical-align:top;\">");
                if (!string.IsNullOrWhiteSpace(position))
                    sb.Append($"<p style=\"font-size:10pt;font-weight:bold;color:#0F172A;margin-bottom:1pt;\">{Encode(position)}</p>");
                if (!string.IsNullOrWhiteSpace(companyMeta))
                    sb.Append($"<p style=\"font-size:9pt;color:#475569;margin-bottom:1pt;\">{Encode(companyMeta)}</p>");
                sb.Append("</td>");
                sb.Append($"<td width=\"28%\" align=\"right\" style=\"vertical-align:top;text-align:right;\"><p style=\"font-size:8.5pt;color:#64748B;text-align:right;\">{Encode(dateRange)}</p></td>");
                sb.Append("</tr></table>");
            }

            if (!string.IsNullOrWhiteSpace(description))
                sb.Append($"<p style=\"font-size:9.5pt;color:#334155;margin-top:2pt;margin-bottom:5pt;\">{EncodeMultiline(description)}</p>");
        }
    }

    private static void AppendEducationSection(
        StringBuilder sb,
        JsonElement root,
        string language,
        ColorPalette palette,
        bool isDarkSidebar,
        bool isTwoColumn)
    {
        var items = GetArrayProperty(root, "education");
        if (items.Count == 0) return;

        AppendSectionTitle(sb, GetLocalizedLabel("education", language), palette, isDarkSidebar);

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

            if (isDarkSidebar || isTwoColumn)
            {
                if (!string.IsNullOrWhiteSpace(institution))
                    sb.Append($"<p style=\"font-size:9.5pt;font-weight:bold;color:#F8FAFC;margin-top:4pt;margin-bottom:1pt;\">{Encode(institution)}</p>");
                if (!string.IsNullOrWhiteSpace(subtitle))
                    sb.Append($"<p style=\"font-size:8.5pt;color:#CBD5E1;margin-bottom:1pt;\">{Encode(subtitle)}</p>");
                if (!string.IsNullOrWhiteSpace(dates))
                    sb.Append($"<p style=\"font-size:8pt;color:#94A3B8;margin-bottom:4pt;\">{Encode(dates)}</p>");
                continue;
            }

            sb.Append("<table width=\"100%\" border=\"0\" cellpadding=\"0\" cellspacing=\"0\" style=\"margin-top:4pt;\"><tr>");
            sb.Append("<td width=\"72%\" style=\"vertical-align:top;\">");
            if (!string.IsNullOrWhiteSpace(institution))
                sb.Append($"<p style=\"font-size:10pt;font-weight:bold;color:#0F172A;margin-bottom:1pt;\">{Encode(institution)}</p>");
            if (!string.IsNullOrWhiteSpace(subtitle))
                sb.Append($"<p style=\"font-size:9pt;color:#475569;margin-bottom:3pt;\">{Encode(subtitle)}</p>");
            sb.Append("</td>");
            sb.Append($"<td width=\"28%\" align=\"right\" style=\"vertical-align:top;text-align:right;\"><p style=\"font-size:8.5pt;color:#64748B;text-align:right;\">{Encode(dates)}</p></td>");
            sb.Append("</tr></table>");
        }
    }

    private static void AppendTagsSection(
        StringBuilder sb,
        JsonElement root,
        string[] propertyNames,
        string title,
        ColorPalette palette,
        bool isDarkSidebar)
    {
        var values = ExtractTagList(root, propertyNames);
        if (values.Count == 0) return;

        AppendSectionTitle(sb, title, palette, isDarkSidebar);

        if (isDarkSidebar)
        {
            var tagsHtml = string.Join(" &nbsp;•&nbsp; ", values.Select(v => $"<span style=\"color:#F1F5F9;\">{Encode(v)}</span>"));
            sb.Append($"<p style=\"font-size:8.5pt;color:#F1F5F9;margin-top:2pt;\">{tagsHtml}</p>");
            return;
        }

        var badges = string.Join(" &nbsp; ",
            values.Select(v => $"<span style=\"background-color:{palette.AccentSoft};color:{palette.HeaderText};font-size:9pt;\">&nbsp;{Encode(v)}&nbsp;</span>"));
        sb.Append($"<p style=\"margin-top:3pt;margin-bottom:4pt;\">{badges}</p>");
    }

    private static void AppendProjectsSection(StringBuilder sb, JsonElement root, string language, ColorPalette palette)
    {
        var items = GetArrayProperty(root, "projects");
        if (items.Count == 0) return;

        AppendSectionTitle(sb, GetLocalizedLabel("projects", language), palette, isDarkSidebar: false);
        foreach (var item in items)
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var name = GetStringProperty(item, "name", "title");
            var url = GetStringProperty(item, "url", "link");
            var desc = GetStringProperty(item, "description");
            if (!string.IsNullOrWhiteSpace(name))
                sb.Append($"<p style=\"font-size:10pt;font-weight:bold;color:#0F172A;margin-top:4pt;\">{Encode(name)}</p>");
            if (!string.IsNullOrWhiteSpace(url))
                sb.Append($"<p style=\"font-size:8.5pt;color:{palette.Accent};\">{Encode(url)}</p>");
            if (!string.IsNullOrWhiteSpace(desc))
                sb.Append($"<p style=\"font-size:9.5pt;color:#334155;\">{EncodeMultiline(desc)}</p>");
        }
    }

    private static void AppendCertificationsSection(
        StringBuilder sb,
        JsonElement root,
        string language,
        ColorPalette palette,
        bool isDarkSidebar)
    {
        var items = GetArrayProperty(root, "certifications", "courses");
        if (items.Count == 0) return;

        AppendSectionTitle(sb, GetLocalizedLabel("certifications", language), palette, isDarkSidebar);
        var textColor = isDarkSidebar ? "#E2E8F0" : "#334155";
        foreach (var item in items)
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                var val = item.GetString();
                if (!string.IsNullOrWhiteSpace(val))
                    sb.Append($"<p style=\"font-size:9pt;color:{textColor};\">• {Encode(val.Trim())}</p>");
                continue;
            }

            if (item.ValueKind != JsonValueKind.Object) continue;

            var title = GetStringProperty(item, "name", "title");
            var issuer = GetStringProperty(item, "issuer", "organization");
            var date = FormatSingleDate(GetStringProperty(item, "date", "year"), language);
            var line = string.Join(" · ", new[] { title, issuer, date }.Where(v => !string.IsNullOrWhiteSpace(v)));
            if (!string.IsNullOrWhiteSpace(line))
                sb.Append($"<p style=\"font-size:9pt;color:{textColor};\">• {Encode(line)}</p>");
        }
    }

    private static void AppendAdditionalInfoSection(StringBuilder sb, JsonElement root, string language, ColorPalette palette)
    {
        var title = GetLocalizedLabel("additionalInfo", language);
        var text = GetStringProperty(root, "additionalInfo", "additional");
        if (!string.IsNullOrWhiteSpace(text))
        {
            AppendSectionTitle(sb, title, palette, isDarkSidebar: false);
            sb.Append($"<p style=\"font-size:9.5pt;color:#334155;\">{EncodeMultiline(text)}</p>");
            return;
        }

        var items = GetArrayProperty(root, "additionalInfo", "additional");
        if (items.Count == 0) return;

        AppendSectionTitle(sb, title, palette, isDarkSidebar: false);
        foreach (var item in items)
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                var val = item.GetString();
                if (!string.IsNullOrWhiteSpace(val))
                    sb.Append($"<p style=\"font-size:9.5pt;color:#334155;\">• {Encode(val.Trim())}</p>");
            }
        }
    }

    private static void AppendCustomSection(
        StringBuilder sb,
        JsonElement root,
        string sectionKey,
        string language,
        ColorPalette palette,
        bool isDarkSidebar)
    {
        JsonElement element = default;
        var found = false;
        foreach (var prop in root.EnumerateObject())
        {
            if (string.Equals(NormalizeBodySectionKey(prop.Name), sectionKey, StringComparison.OrdinalIgnoreCase))
            {
                element = prop.Value;
                found = true;
                break;
            }
        }

        if (!found)
            return;

        if (element.ValueKind == JsonValueKind.String)
        {
            var str = element.GetString();
            if (!string.IsNullOrWhiteSpace(str))
            {
                AppendSectionTitle(sb, GetLocalizedLabel(sectionKey, language), palette, isDarkSidebar);
                sb.Append($"<p style=\"font-size:9.5pt;\">{EncodeMultiline(str)}</p>");
            }
        }
        else if (element.ValueKind == JsonValueKind.Array && element.GetArrayLength() > 0)
        {
            AppendSectionTitle(sb, GetLocalizedLabel(sectionKey, language), palette, isDarkSidebar);
            foreach (var item in element.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String)
                {
                    var val = item.GetString();
                    if (!string.IsNullOrWhiteSpace(val))
                        sb.Append($"<p style=\"font-size:9.5pt;\">• {Encode(val.Trim())}</p>");
                }
                else if (item.ValueKind == JsonValueKind.Object)
                {
                    var parts = new List<string>();
                    foreach (var prop in item.EnumerateObject())
                    {
                        if (string.Equals(prop.Name, "id", StringComparison.OrdinalIgnoreCase))
                            continue;
                        if (prop.Value.ValueKind == JsonValueKind.String)
                        {
                            var val = prop.Value.GetString();
                            if (!string.IsNullOrWhiteSpace(val))
                                parts.Add(val.Trim());
                        }
                    }
                    if (parts.Count > 0)
                        sb.Append($"<p style=\"font-size:9.5pt;\">{Encode(string.Join(" · ", parts))}</p>");
                }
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

    private static string Encode(string value) => WebUtility.HtmlEncode(value);

    private static string EncodeMultiline(string value)
    {
        var normalized = value.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\r", "\n", StringComparison.Ordinal);
        return WebUtility.HtmlEncode(normalized).Replace("\n", "<br/>", StringComparison.Ordinal);
    }

    private static string NormalizeBodySectionKey(string key) =>
        key.Trim().ToLowerInvariant() switch
        {
            "personal" or "basics" or "personalinfo" or "about" or "objective" or "profile" or "summary" => "summary",
            "work" or "workexperience" or "employment" or "experience" => "experience",
            "studies" or "schooling" or "education" => "education",
            "certificates" or "courses" or "certifications" => "certifications",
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
        (key.Trim().ToLowerInvariant(), language) switch
        {
            ("defaulttitle", "en") => "Resume",
            ("defaulttitle", "pl") => "CV",
            ("defaulttitle", _) => "Резюме",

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

            ("additionalinfo", "en") => "Additional Information",
            ("additionalinfo", "pl") => "Dodatkowe informacje",
            ("additionalinfo", _) => "Додаткова інформація",

            _ => key.Trim()
        };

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

    private static string ResolveWordFontName(string? fontKey)
    {
        if (string.IsNullOrWhiteSpace(fontKey))
            return "Calibri";

        return fontKey.Trim().ToLowerInvariant() switch
        {
            "inter" => "Calibri",
            "roboto" => "Calibri",
            "open-sans" or "opensans" => "Open Sans",
            "lato" => "Lato",
            "montserrat" => "Montserrat",
            "merriweather" => "Merriweather",
            "playfair-display" or "playfair" => "Playfair Display",
            "pt-serif" or "ptserif" => "PT Serif",
            "georgia" => "Georgia",
            "calibri" => "Calibri",
            _ => fontKey.Trim()
        };
    }

    private static string? DetectOpenXmlSupportedImageMimeType(byte[] bytes)
    {
        if (bytes.Length >= 8 &&
            bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
            return "image/png";

        if (bytes.Length >= 3 &&
            bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            return "image/jpeg";

        return null;
    }
}
