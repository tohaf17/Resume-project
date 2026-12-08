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
        var wordHtml = BuildFallbackHtml(snapshot, photoDataUrl, resolvedFont);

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
                        // Розтягуємо двоколонкову таблицю на повну висоту аркуша A4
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

            // Word завжди вимагає абзац після таблиці — робимо його висотою 1pt, щоб він не переносився на 2-гу сторінку
            if (body.LastChild is Table)
            {
                body.AppendChild(new Paragraph(
                    new ParagraphProperties(
                        new SpacingBetweenLines
                        {
                            Before = "0",
                            After = "0",
                            Line = "20",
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
                    Top = 280,
                    Bottom = 280,
                    Left = 420,
                    Right = 420
                }));

            mainPart.Document.Save();
        }

        return outputStream.ToArray();
    }

    private static readonly Guid ModernTwoColumnTemplateId =
        Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    private static readonly HashSet<string> SidebarSectionKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "contacts",
        "contact",
        "skills",
        "languages",
        "certifications",
        "education"
    };

    private static string BuildFallbackHtml(ExportSnapshot snapshot, string? photoDataUrl, string resolvedFont)
    {
        var isUk = string.Equals(snapshot.Language, "uk", StringComparison.OrdinalIgnoreCase);
        var isTwoColumn = snapshot.TemplateId == ModernTwoColumnTemplateId;

        var orderedKeys = new List<string>();
        var sections = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(snapshot.ContentJson))
        {
            try
            {
                using var doc = JsonDocument.Parse(snapshot.ContentJson);
                if (doc.RootElement.ValueKind == JsonValueKind.Object)
                {
                    foreach (var prop in doc.RootElement.EnumerateObject())
                    {
                        sections[prop.Name] = prop.Value.Clone();
                    }

                    if (!string.IsNullOrWhiteSpace(snapshot.BlocksOrder))
                    {
                        try
                        {
                            var parsedOrder = JsonSerializer.Deserialize<List<string>>(snapshot.BlocksOrder);
                            if (parsedOrder is not null)
                            {
                                foreach (var key in parsedOrder)
                                {
                                    if (!string.IsNullOrWhiteSpace(key) && !orderedKeys.Contains(key, StringComparer.OrdinalIgnoreCase))
                                    {
                                        orderedKeys.Add(key);
                                    }
                                }
                            }
                        }
                        catch (JsonException)
                        {
                            // Ігноруємо невалідний JSON порядку блоків
                        }
                    }

                    foreach (var key in sections.Keys)
                    {
                        if (!orderedKeys.Contains(key, StringComparer.OrdinalIgnoreCase))
                        {
                            orderedKeys.Add(key);
                        }
                    }

                    if (TryGetPersonalSummary(sections, out _)
                        && !orderedKeys.Contains("summary", StringComparer.OrdinalIgnoreCase))
                    {
                        orderedKeys.Add("summary");
                    }
                }
            }
            catch (JsonException)
            {
                // Ігноруємо невалідний JSON контенту
            }
        }

        if (isTwoColumn)
        {
            var leftSb = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(photoDataUrl))
            {
                leftSb.Append($"<p><img src=\"{photoDataUrl}\" width=\"96\" height=\"96\" /></p>");
            }

            if (!string.IsNullOrWhiteSpace(snapshot.Title))
            {
                leftSb.Append($"<p style=\"font-size:16pt;font-weight:bold;color:#FFFFFF;\">{WebUtility.HtmlEncode(snapshot.Title)}</p>");
            }

            var rightSb = new StringBuilder();
            var renderedSections = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var key in orderedKeys)
            {
                var normalizedKey = NormalizeSectionKey(key);
                if (normalizedKey == "personalInfo")
                {
                    if (!TryGetPersonalSummary(sections, out _))
                        continue;
                    normalizedKey = "summary";
                }

                if (!renderedSections.Add(normalizedKey))
                    continue;

                if (!TryGetSectionElement(sections, normalizedKey, out var element))
                    continue;

                var sectionTitle = GetSectionTitle(normalizedKey, isUk);
                var targetSb = SidebarSectionKeys.Contains(normalizedKey) ? leftSb : rightSb;
                var headingColor = SidebarSectionKeys.Contains(normalizedKey) ? "#E2E8F0" : "#111827";
                targetSb.Append($"<p style=\"font-size:11pt;font-weight:bold;margin-top:10pt;color:{headingColor};\">{WebUtility.HtmlEncode(sectionTitle)}</p>");
                AppendJsonSection(targetSb, element);
            }

            return $"<table width=\"100%\" border=\"0\" cellpadding=\"0\" cellspacing=\"0\" style=\"font-family:{WebUtility.HtmlEncode(resolvedFont)};\">"
                + $"<tr><td width=\"34%\" bgcolor=\"#1E293B\" style=\"background-color:#1E293B;color:#FFFFFF;vertical-align:top;\">{leftSb}</td>"
                + $"<td width=\"66%\" style=\"background-color:#FFFFFF;color:#111827;vertical-align:top;\">{rightSb}</td></tr></table>";
        }

        var sb = new StringBuilder();
        sb.Append($"<div style=\"font-family:{WebUtility.HtmlEncode(resolvedFont)};color:#111827;\">");

        if (!string.IsNullOrWhiteSpace(photoDataUrl))
        {
            sb.Append($"<p><img src=\"{photoDataUrl}\" width=\"96\" height=\"96\" /></p>");
        }

        if (!string.IsNullOrWhiteSpace(snapshot.Title))
        {
            sb.Append($"<p style=\"font-size:18pt;font-weight:bold;\">{WebUtility.HtmlEncode(snapshot.Title)}</p>");
        }

        var renderedClassicSections = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in orderedKeys)
        {
            var normalizedKey = NormalizeSectionKey(key);
            if (normalizedKey == "personalInfo")
            {
                if (!TryGetPersonalSummary(sections, out _))
                    continue;
                normalizedKey = "summary";
            }

            if (!renderedClassicSections.Add(normalizedKey))
                continue;

            if (!TryGetSectionElement(sections, normalizedKey, out var element))
                continue;

            var sectionTitle = GetSectionTitle(normalizedKey, isUk);
            sb.Append($"<p style=\"font-size:11pt;font-weight:bold;margin-top:10pt;\">{WebUtility.HtmlEncode(sectionTitle)}</p>");
            AppendJsonSection(sb, element);
        }

        sb.Append("</div>");
        return sb.ToString();
    }

    private static string GetSectionTitle(string key, bool isUk) =>
        key.Trim().ToLowerInvariant() switch
        {
            "contacts" or "contact" => isUk ? "КОНТАКТИ" : "CONTACTS",
            "summary" => isUk ? "ПРО СЕБЕ" : "SUMMARY",
            "experience" => isUk ? "ДОСВІД РОБОТИ" : "EXPERIENCE",
            "skills" => isUk ? "НАВИЧКИ" : "SKILLS",
            "education" => isUk ? "ОСВІТА" : "EDUCATION",
            "languages" => isUk ? "МОВИ" : "LANGUAGES",
            "projects" => isUk ? "ПРОЄКТИ" : "PROJECTS",
            "certifications" => isUk ? "СЕРТИФІКАТИ" : "CERTIFICATIONS",
            _ => key.Trim().ToUpperInvariant()
        };

    private static string NormalizeSectionKey(string key) =>
        key.Trim().ToLowerInvariant() switch
        {
            "personal" or "basics" or "personalinfo" => "personalInfo",
            "about" or "objective" or "profile" => "summary",
            "work" or "workexperience" or "employment" => "experience",
            "studies" or "schooling" => "education",
            "certificates" or "courses" => "certifications",
            "additional" or "additionalinformation" => "additionalInfo",
            _ => key.Trim()
        };

    private static bool TryGetSectionElement(
        IReadOnlyDictionary<string, JsonElement> sections,
        string normalizedKey,
        out JsonElement element)
    {
        if (normalizedKey == "summary" && TryGetPersonalSummary(sections, out element))
            return true;

        foreach (var pair in sections)
        {
            if (string.Equals(NormalizeSectionKey(pair.Key), normalizedKey, StringComparison.OrdinalIgnoreCase))
            {
                element = pair.Value;
                return true;
            }
        }

        element = default;
        return false;
    }

    private static bool TryGetPersonalSummary(
        IReadOnlyDictionary<string, JsonElement> sections,
        out JsonElement summary)
    {
        foreach (var pair in sections)
        {
            if (NormalizeSectionKey(pair.Key) != "personalInfo" || pair.Value.ValueKind != JsonValueKind.Object)
                continue;

            foreach (var property in pair.Value.EnumerateObject())
            {
                if (string.Equals(property.Name, "summary", StringComparison.OrdinalIgnoreCase)
                    && property.Value.ValueKind == JsonValueKind.String
                    && !string.IsNullOrWhiteSpace(property.Value.GetString()))
                {
                    summary = property.Value.Clone();
                    return true;
                }
            }
        }

        summary = default;
        return false;
    }

    private static void AppendJsonSection(StringBuilder sb, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                var str = element.GetString();
                if (!string.IsNullOrWhiteSpace(str))
                {
                    sb.Append($"<p>{WebUtility.HtmlEncode(str)}</p>");
                }
                break;

            case JsonValueKind.Array:
                var inlineItems = new List<string>();
                foreach (var item in element.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.String)
                    {
                        var val = item.GetString();
                        if (!string.IsNullOrWhiteSpace(val))
                            inlineItems.Add(WebUtility.HtmlEncode(val));
                    }
                    else if (item.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var prop in item.EnumerateObject())
                        {
                            if (prop.Value.ValueKind == JsonValueKind.String)
                            {
                                var val = prop.Value.GetString();
                                if (!string.IsNullOrWhiteSpace(val))
                                    sb.Append($"<p>{WebUtility.HtmlEncode(val)}</p>");
                            }
                        }
                    }
                }

                if (inlineItems.Count > 0)
                {
                    sb.Append($"<p>{string.Join(" • ", inlineItems)}</p>");
                }
                break;

            case JsonValueKind.Object:
                foreach (var prop in element.EnumerateObject())
                {
                    if (prop.Value.ValueKind == JsonValueKind.String)
                    {
                        var val = prop.Value.GetString();
                        if (!string.IsNullOrWhiteSpace(val))
                            sb.Append($"<p>{WebUtility.HtmlEncode(val)}</p>");
                    }
                }
                break;
        }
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
