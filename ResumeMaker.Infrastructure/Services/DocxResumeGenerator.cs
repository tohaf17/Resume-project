using System.Buffers.Binary;
using System.Text.Json;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using ResumeMaker.Application.DTOs.Export;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Domain.Entities;
using A = DocumentFormat.OpenXml.Drawing;
using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using PIC = DocumentFormat.OpenXml.Drawing.Pictures;

namespace ResumeMaker.Infrastructure.Services;

public sealed partial class DocxResumeGenerator : IResumeDocumentGenerator
{
    public ExportFormat Format => ExportFormat.Docx;

    public async Task<byte[]> GenerateAsync(
        ExportSnapshot snapshot,
        Stream? photoStream,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        byte[]? photoBytes = null;
        if (photoStream is not null)
        {
            using var photoBuffer = new MemoryStream();
            await photoStream.CopyToAsync(photoBuffer, cancellationToken);
            if (photoBuffer.Length > 0)
            {
                photoBytes = photoBuffer.ToArray();
            }
        }

        var fontFamily = ResolveFontFamily(snapshot.FontFamily);
        var accentHex = ResolveAccentColorHex(snapshot.ColorScheme);
        var language = ResolveLanguage(snapshot.Language);

        using var outputStream = new MemoryStream();

        using (var wordDocument = WordprocessingDocument.Create(
                   outputStream,
                   WordprocessingDocumentType.Document,
                   autoSave: true))
        {
            var mainPart = wordDocument.AddMainDocumentPart();
            mainPart.Document = new Document(new Body());
            var body = mainPart.Document.Body!;

            ConfigurePageMargins(body);

            if (photoBytes is not null)
            {
                AppendPhotoParagraph(mainPart, body, photoBytes, snapshot.PhotoContentType);
            }

            var titleText = string.IsNullOrWhiteSpace(snapshot.Title)
                ? (language switch { "en" => "Resume", "pl" => "CV", _ => "Резюме" })
                : snapshot.Title.Trim();

            body.AppendChild(CreateStyledParagraph(
                text: titleText,
                fontFamily: fontFamily,
                fontSizeHalfPoints: "40",
                colorHex: accentHex,
                bold: true,
                spaceAfterTwips: "160"));

            RenderContentSections(body, snapshot.ContentJson, snapshot.BlocksOrder, fontFamily, accentHex, language);

            mainPart.Document.Save();
        }

        return outputStream.ToArray();
    }

    private static void ConfigurePageMargins(Body body)
    {
        body.AppendChild(new SectionProperties(
            new PageMargin
            {
                Top = 1000,
                Bottom = 1000,
                Left = 1100,
                Right = 1100
            }));
    }

    private static void RenderContentSections(
        Body body,
        string contentJson,
        string? blocksOrderRaw,
        string fontFamily,
        string accentHex,
        string language)
    {
        if (string.IsNullOrWhiteSpace(contentJson))
            return;

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(contentJson);
        }
        catch (JsonException)
        {
            body.AppendChild(CreateStyledParagraph(contentJson, fontFamily, "22", "222222", false, "100"));
            return;
        }

        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                RenderJsonElement(body, doc.RootElement, fontFamily, indentLevel: 0);
                return;
            }

            var properties = new Dictionary<string, JsonProperty>(StringComparer.OrdinalIgnoreCase);
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                properties[prop.Name] = prop;
            }

            var orderedKeys = ParseBlocksOrder(blocksOrderRaw);
            var renderedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var key in orderedKeys)
            {
                if (properties.TryGetValue(key, out var prop) && !IsEmptyValue(prop.Value))
                {
                    AppendSection(body, prop.Name, prop.Value, fontFamily, accentHex, language);
                    renderedKeys.Add(prop.Name);
                }
            }

            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (renderedKeys.Contains(prop.Name) || IsEmptyValue(prop.Value))
                    continue;

                AppendSection(body, prop.Name, prop.Value, fontFamily, accentHex, language);
            }
        }
    }

    private static void AppendSection(
        Body body,
        string rawKey,
        JsonElement value,
        string fontFamily,
        string accentHex,
        string language)
    {
        var sectionTitle = LocalizeSectionTitle(rawKey, language);

        var heading = CreateStyledParagraph(
            text: sectionTitle.ToUpperInvariant(),
            fontFamily: fontFamily,
            fontSizeHalfPoints: "26",
            colorHex: accentHex,
            bold: true,
            spaceBeforeTwips: "220",
            spaceAfterTwips: "80");

        heading.ParagraphProperties ??= new ParagraphProperties();
        heading.ParagraphProperties.AppendChild(new ParagraphBorders(
            new BottomBorder
            {
                Val = BorderValues.Single,
                Color = accentHex,
                Size = 6,
                Space = 4
            }));

        body.AppendChild(heading);

        RenderJsonElement(body, value, fontFamily, indentLevel: 0);
    }

    private static void RenderJsonElement(
        Body body,
        JsonElement element,
        string fontFamily,
        int indentLevel)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                var str = element.GetString();
                if (!string.IsNullOrWhiteSpace(str))
                {
                    foreach (var line in str.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                    {
                        body.AppendChild(CreateStyledParagraph(
                            text: line.Trim(),
                            fontFamily: fontFamily,
                            fontSizeHalfPoints: "22",
                            colorHex: "222222",
                            bold: false,
                            spaceAfterTwips: "80",
                            leftIndentTwips: indentLevel * 240));
                    }
                }
                break;

            case JsonValueKind.Number:
            case JsonValueKind.True:
            case JsonValueKind.False:
                body.AppendChild(CreateStyledParagraph(
                    text: element.ToString(),
                    fontFamily: fontFamily,
                    fontSizeHalfPoints: "22",
                    colorHex: "222222",
                    bold: false,
                    spaceAfterTwips: "80",
                    leftIndentTwips: indentLevel * 240));
                break;

            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    if (IsEmptyValue(item))
                        continue;

                    if (item.ValueKind is JsonValueKind.String or JsonValueKind.Number)
                    {
                        body.AppendChild(CreateStyledParagraph(
                            text: $"• {item}",
                            fontFamily: fontFamily,
                            fontSizeHalfPoints: "22",
                            colorHex: "222222",
                            bold: false,
                            spaceAfterTwips: "60",
                            leftIndentTwips: (indentLevel + 1) * 240));
                    }
                    else
                    {
                        RenderJsonElement(body, item, fontFamily, indentLevel);
                        body.AppendChild(CreateStyledParagraph(
                            text: string.Empty,
                            fontFamily: fontFamily,
                            fontSizeHalfPoints: "12",
                            colorHex: "222222",
                            bold: false,
                            spaceAfterTwips: "40"));
                    }
                }
                break;

            case JsonValueKind.Object:
                foreach (var prop in element.EnumerateObject())
                {
                    if (IsEmptyValue(prop.Value))
                        continue;

                    if (prop.Value.ValueKind is JsonValueKind.String or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False)
                    {
                        var isPrimaryField = prop.Name.Equals("position", StringComparison.OrdinalIgnoreCase) ||
                                             prop.Name.Equals("title", StringComparison.OrdinalIgnoreCase) ||
                                             prop.Name.Equals("degree", StringComparison.OrdinalIgnoreCase) ||
                                             prop.Name.Equals("fullName", StringComparison.OrdinalIgnoreCase) ||
                                             prop.Name.Equals("name", StringComparison.OrdinalIgnoreCase);

                        var textValue = prop.Value.ToString();
                        if (string.IsNullOrWhiteSpace(textValue))
                            continue;

                        body.AppendChild(CreateStyledParagraph(
                            text: textValue,
                            fontFamily: fontFamily,
                            fontSizeHalfPoints: isPrimaryField ? "24" : "22",
                            colorHex: isPrimaryField ? "111111" : "333333",
                            bold: isPrimaryField,
                            spaceAfterTwips: "60",
                            leftIndentTwips: indentLevel * 240));
                    }
                    else
                    {
                        RenderJsonElement(body, prop.Value, fontFamily, indentLevel + 1);
                    }
                }
                break;
        }
    }

    private static Paragraph CreateStyledParagraph(
        string text,
        string fontFamily,
        string fontSizeHalfPoints,
        string colorHex,
        bool bold,
        string? spaceAfterTwips = null,
        string? spaceBeforeTwips = null,
        int leftIndentTwips = 0)
    {
        var runProps = new RunProperties(
            new RunFonts
            {
                Ascii = fontFamily,
                HighAnsi = fontFamily,
                ComplexScript = fontFamily
            },
            new FontSize { Val = fontSizeHalfPoints },
            new FontSizeComplexScript { Val = fontSizeHalfPoints },
            new Color { Val = colorHex });

        if (bold)
        {
            runProps.AppendChild(new Bold());
        }

        var paragraphProps = new ParagraphProperties();
        if (spaceBeforeTwips is not null || spaceAfterTwips is not null)
        {
            paragraphProps.AppendChild(new SpacingBetweenLines
            {
                Before = spaceBeforeTwips,
                After = spaceAfterTwips
            });
        }

        if (leftIndentTwips > 0)
        {
            paragraphProps.AppendChild(new Indentation { Left = leftIndentTwips.ToString() });
        }

        var run = new Run(runProps, new Text(text) { Space = SpaceProcessingModeValues.Preserve });
        return new Paragraph(paragraphProps, run);
    }

    private static void AppendPhotoParagraph(
        MainDocumentPart mainPart,
        Body body,
        byte[] photoBytes,
        string? contentType)
    {
        var partType = ResolveImagePartType(contentType, photoBytes);
        var imagePart = mainPart.AddImagePart(partType);

        using (var stream = new MemoryStream(photoBytes))
        {
            imagePart.FeedData(stream);
        }

        var relationshipId = mainPart.GetIdOfPart(imagePart);

        var (widthPx, heightPx) = TryGetImageDimensions(photoBytes, out var w, out var h)
            ? (w, h)
            : (120, 120);

        const int maxWidthPx = 130;
        if (widthPx > maxWidthPx)
        {
            heightPx = (int)Math.Round(heightPx * ((double)maxWidthPx / widthPx));
            widthPx = maxWidthPx;
        }

        long widthEmus = Math.Max(1, widthPx) * 9525L;
        long heightEmus = Math.Max(1, heightPx) * 9525L;

        var element = new Drawing(
            new DW.Inline(
                new DW.Extent { Cx = widthEmus, Cy = heightEmus },
                new DW.EffectExtent { LeftEdge = 0L, TopEdge = 0L, RightEdge = 0L, BottomEdge = 0L },
                new DW.DocProperties { Id = 1U, Name = "ProfilePhoto" },
                new DW.NonVisualGraphicFrameDrawingProperties(
                    new A.GraphicFrameLocks { NoChangeAspect = true }),
                new A.Graphic(
                    new A.GraphicData(
                        new PIC.Picture(
                            new PIC.NonVisualPictureProperties(
                                new PIC.NonVisualDrawingProperties { Id = 0U, Name = "photo" },
                                new PIC.NonVisualPictureDrawingProperties()),
                            new PIC.BlipFill(
                                new A.Blip { Embed = relationshipId },
                                new A.Stretch(new A.FillRectangle())),
                            new PIC.ShapeProperties(
                                new A.Transform2D(
                                    new A.Offset { X = 0L, Y = 0L },
                                    new A.Extents { Cx = widthEmus, Cy = heightEmus }),
                                new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Rectangle })))
                    { Uri = "http://schemas.openxmlformats.org/drawingml/2006/picture" }))
            {
                DistanceFromTop = 0U,
                DistanceFromBottom = 0U,
                DistanceFromLeft = 0U,
                DistanceFromRight = 0U
            });

        body.AppendChild(new Paragraph(new Run(element)));
    }

    private static PartTypeInfo ResolveImagePartType(string? contentType, byte[] bytes)
    {
        if (!string.IsNullOrWhiteSpace(contentType))
        {
            if (contentType.Contains("png", StringComparison.OrdinalIgnoreCase))
                return ImagePartType.Png;
            if (contentType.Contains("webp", StringComparison.OrdinalIgnoreCase))
                return new PartTypeInfo("image/webp", ".webp");
            if (contentType.Contains("gif", StringComparison.OrdinalIgnoreCase))
                return ImagePartType.Gif;
            if (contentType.Contains("jpeg", StringComparison.OrdinalIgnoreCase) ||
                contentType.Contains("jpg", StringComparison.OrdinalIgnoreCase))
                return ImagePartType.Jpeg;
        }

        if (bytes.Length >= 4 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
            return ImagePartType.Png;

        return ImagePartType.Jpeg;
    }

    private static bool TryGetImageDimensions(byte[] bytes, out int width, out int height)
    {
        width = 0;
        height = 0;

        if (bytes.Length >= 24 &&
            bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
        {
            width = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4));
            height = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20, 4));
            return width > 0 && height > 0;
        }

        if (bytes.Length >= 4 && bytes[0] == 0xFF && bytes[1] == 0xD8)
        {
            int i = 2;
            while (i + 9 < bytes.Length)
            {
                if (bytes[i] != 0xFF)
                {
                    i++;
                    continue;
                }

                byte marker = bytes[i + 1];
                if (marker == 0xC0 || marker == 0xC2)
                {
                    height = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(i + 5, 2));
                    width = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(i + 7, 2));
                    return width > 0 && height > 0;
                }

                if (marker == 0xD9 || marker == 0xDA)
                    break;

                int segmentLength = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(i + 2, 2));
                if (segmentLength < 2)
                    break;

                i += 2 + segmentLength;
            }
        }

        return false;
    }

    private static List<string> ParseBlocksOrder(string? blocksOrderRaw)
    {
        if (string.IsNullOrWhiteSpace(blocksOrderRaw))
            return [];

        var trimmed = blocksOrderRaw.Trim();
        if (trimmed.StartsWith('['))
        {
            try
            {
                return JsonSerializer.Deserialize<List<string>>(trimmed) ?? [];
            }
            catch (JsonException)
            {
                return [];
            }
        }

        return trimmed
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
    }

    private static bool IsEmptyValue(JsonElement element)
    {
        return element.ValueKind switch
        {
            JsonValueKind.Null or JsonValueKind.Undefined => true,
            JsonValueKind.String => string.IsNullOrWhiteSpace(element.GetString()),
            JsonValueKind.Array => element.GetArrayLength() == 0,
            JsonValueKind.Object => !element.EnumerateObject().Any(),
            _ => false
        };
    }

    private static string ResolveLanguage(string? language) =>
        language?.Trim().ToLowerInvariant() switch
        {
            "en" => "en",
            "pl" => "pl",
            _ => "uk"
        };

    private static string LocalizeSectionTitle(string rawKey, string language) =>
        (rawKey.Trim().ToLowerInvariant(), language) switch
        {
            ("personalinfo" or "personal" or "basics", "en") => "Personal Info",
            ("personalinfo" or "personal" or "basics", "pl") => "Dane osobowe",
            ("personalinfo" or "personal" or "basics", _) => "Особиста інформація",

            ("summary" or "about" or "objective", "en") => "Summary",
            ("summary" or "about" or "objective", "pl") => "Podsumowanie",
            ("summary" or "about" or "objective", _) => "Про себе",

            ("experience" or "workexperience" or "work", "en") => "Experience",
            ("experience" or "workexperience" or "work", "pl") => "Doświadczenie",
            ("experience" or "workexperience" or "work", _) => "Досвід роботи",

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

            ("certifications" or "courses", "en") => "Certifications",
            ("certifications" or "courses", "pl") => "Certyfikaty",
            ("certifications" or "courses", _) => "Сертифікати",

            ("additionalinfo" or "additional", "en") => "Additional Information",
            ("additionalinfo" or "additional", "pl") => "Dodatkowe informacje",
            ("additionalinfo" or "additional", _) => "Додаткова інформація",

            _ => rawKey
        };

    private static string SplitCamelCase(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return input;

        var spaced = CamelCaseRegex().Replace(input.Replace('_', ' '), " $1").Trim();
        return char.ToUpperInvariant(spaced[0]) + spaced[1..];
    }

    private static string ResolveFontFamily(string? fontFamily)
        => string.IsNullOrWhiteSpace(fontFamily) ? "Calibri" : fontFamily.Trim();

    private static string ResolveAccentColorHex(string? colorScheme)
    {
        if (string.IsNullOrWhiteSpace(colorScheme))
            return "1F4E79";

        var cleaned = colorScheme.Trim().TrimStart('#');
        return cleaned.Length == 6 && cleaned.All(Uri.IsHexDigit)
            ? cleaned.ToUpperInvariant()
            : "1F4E79";
    }

    [GeneratedRegex("([A-Z])")]
    private static partial Regex CamelCaseRegex();
}