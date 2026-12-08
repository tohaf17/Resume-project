using System.Text.Json;
using System.Text.RegularExpressions;

namespace ResumeMaker.Infrastructure.Services;

public static partial class ResumeCustomizationValidator
{
    [GeneratedRegex("^#[0-9A-Fa-f]{6}$", RegexOptions.CultureInvariant)]
    private static partial Regex HexColorRegex();

    // 5 Free + 3 Pro кольорів (ключі синхронізовані з COLOR_SCHEMES у resumeSchema.ts)
    public static readonly IReadOnlyDictionary<string, string> SupportedColorHexMap =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            // Free (5)
            ["blue"] = "#2563EB",
            ["slate"] = "#0F172A",
            ["emerald"] = "#059669",
            ["teal"] = "#0D9488",
            ["navy"] = "#3730A3",

            // Pro (3)
            ["amber"] = "#B45309",
            ["burgundy"] = "#9F1239",
            ["violet"] = "#6D28D9"
        };

    private static readonly HashSet<string> PremiumColors = new(StringComparer.OrdinalIgnoreCase)
    {
        "amber",
        "burgundy",
        "violet",
        "#B45309",
        "#9F1239",
        "#6D28D9"
    };

    // 5 Free + 5 Pro шрифтів (синхронізовані з FONT_FAMILIES у resumeSchema.ts) + базові системні для сумісності
    public static readonly IReadOnlyList<string> SupportedExportFonts =
    [
        // Free (5)
        "Inter",
        "Roboto",
        "Open Sans",
        "PT Sans",
        "Georgia",

        // Pro (5)
        "Montserrat",
        "Manrope",
        "Playfair Display",
        "Lora",
        "Merriweather",

        // Legacy / сумісність зі старими шаблонами
        "Lato",
        "Times New Roman",
        "Arial",
        "Calibri",
        "DejaVu Sans"
    ];

    private static readonly HashSet<string> PremiumFonts = new(StringComparer.OrdinalIgnoreCase)
    {
        "Montserrat",
        "Manrope",
        "Playfair Display",
        "Lora",
        "Merriweather"
    };

    public static bool IsPremiumColor(string colorScheme) =>
        !string.IsNullOrWhiteSpace(colorScheme) && PremiumColors.Contains(colorScheme.Trim());

    public static bool IsPremiumFont(string fontFamily) =>
        !string.IsNullOrWhiteSpace(fontFamily) && PremiumFonts.Contains(fontFamily.Trim());

    public static readonly IReadOnlyList<string> DefaultAllowedBlocks =
    [
        "personalInfo",
        "summary",
        "experience",
        "education",
        "skills",
        "projects",
        "certifications",
        "languages",
        "additionalInfo"
    ];

    public static readonly IReadOnlyList<string> DefaultRequiredBlocks =
    [
        "personalInfo"
    ];

    public static readonly IReadOnlyList<string> SupportedLanguages =
    [
        "uk",
        "en",
        "pl"
    ];

    public static string ValidateAndNormalizeColor(string? colorScheme, string? structureSchemaJson)
    {
        if (string.IsNullOrWhiteSpace(colorScheme))
        {
            throw new ArgumentException("Колір оформлення (colorScheme) не може бути порожнім.");
        }

        var trimmed = colorScheme.Trim();

        // Шукаємо канонічний ключ ("blue", "burgundy" тощо)
        var canonicalKey = SupportedColorHexMap.Keys.FirstOrDefault(
            k => string.Equals(k, trimmed, StringComparison.OrdinalIgnoreCase));

        string? matchedHex = canonicalKey is not null ? SupportedColorHexMap[canonicalKey] : null;

        // Якщо передано HEX-код ("#2563EB"), зіставляємо з ключем або залишаємо валідний HEX
        if (canonicalKey is null && HexColorRegex().IsMatch(trimmed))
        {
            var upperHex = trimmed.ToUpperInvariant();
            var byHex = SupportedColorHexMap.FirstOrDefault(
                kv => string.Equals(kv.Value, upperHex, StringComparison.OrdinalIgnoreCase));

            canonicalKey = byHex.Key ?? upperHex;
            matchedHex = upperHex;
        }

        if (canonicalKey is null)
        {
            throw new ArgumentException(
                $"Непідтримувана кольорова схема '{trimmed}'. Доступні схеми: {string.Join(", ", SupportedColorHexMap.Keys)}.");
        }

        var allowedColors = ReadStringArrayFromSchema(structureSchemaJson, "allowedColors");
        if (allowedColors is { Count: > 0 })
        {
            var isAllowed = allowedColors.Any(c =>
                string.Equals(c.Trim(), canonicalKey, StringComparison.OrdinalIgnoreCase) ||
                (matchedHex is not null && string.Equals(c.Trim(), matchedHex, StringComparison.OrdinalIgnoreCase)));

            if (!isAllowed)
            {
                throw new ArgumentException($"Колір '{canonicalKey}' не підтримується обраним шаблоном.");
            }
        }

        return canonicalKey;
    }

    public static string ValidateAndNormalizeFont(string? fontFamily, string? structureSchemaJson)
    {
        if (string.IsNullOrWhiteSpace(fontFamily))
        {
            throw new ArgumentException("Шрифт (fontFamily) не може бути порожнім.");
        }

        var trimmed = fontFamily.Trim();

        var schemaFonts = ReadStringArrayFromSchema(structureSchemaJson, "allowedFonts");
        var effectiveAllowedFonts = schemaFonts is { Count: > 0 }
            ? schemaFonts
                .Where(sf => SupportedExportFonts.Any(ef => string.Equals(ef, sf.Trim(), StringComparison.OrdinalIgnoreCase)))
                .ToList()
            : SupportedExportFonts;

        var matchedFont = effectiveAllowedFonts.FirstOrDefault(
            f => string.Equals(f, trimmed, StringComparison.OrdinalIgnoreCase));

        if (matchedFont is null)
        {
            throw new ArgumentException(
                $"Шрифт '{trimmed}' не підтримується шаблоном або системою експорту. Доступні шрифти: {string.Join(", ", effectiveAllowedFonts)}.");
        }

        return SupportedExportFonts.FirstOrDefault(
            f => string.Equals(f, matchedFont, StringComparison.OrdinalIgnoreCase)) ?? matchedFont;
    }

    public static IReadOnlyList<string> ValidateAndNormalizeBlocksOrder(
        IReadOnlyList<string>? blocksOrder,
        string? structureSchemaJson)
    {
        if (blocksOrder is null || blocksOrder.Count == 0)
        {
            throw new ArgumentException("Список порядку блоків (blocksOrder) не може бути порожнім.");
        }

        var allowedBlocks = ReadStringArrayFromSchema(structureSchemaJson, "allowedBlocks");
        if (allowedBlocks is null || allowedBlocks.Count == 0)
        {
            allowedBlocks = DefaultAllowedBlocks;
        }

        var requiredBlocks = ReadStringArrayFromSchema(structureSchemaJson, "requiredBlocks")
            ?? DefaultRequiredBlocks;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var normalizedOrder = new List<string>(blocksOrder.Count);

        foreach (var rawBlock in blocksOrder)
        {
            if (string.IsNullOrWhiteSpace(rawBlock))
            {
                throw new ArgumentException("Ключ блоку в blocksOrder не може бути порожнім.");
            }

            var trimmed = rawBlock.Trim();

            if (!seen.Add(trimmed))
            {
                throw new ArgumentException($"Список blocksOrder містить дублікат блоку: '{trimmed}'.");
            }

            var canonicalBlock = allowedBlocks.FirstOrDefault(
                b => string.Equals(b, trimmed, StringComparison.OrdinalIgnoreCase));

            if (canonicalBlock is null)
            {
                throw new ArgumentException(
                    $"Невідомий ключ блоку '{trimmed}' для схеми обраного шаблону.");
            }

            normalizedOrder.Add(canonicalBlock);
        }

        var missingRequired = requiredBlocks
            .Where(req => !seen.Contains(req))
            .ToList();

        if (missingRequired.Count > 0)
        {
            throw new ArgumentException(
                $"У списку blocksOrder пропущено обов'язкові блоки шаблону: {string.Join(", ", missingRequired)}.");
        }

        return normalizedOrder;
    }

    private static IReadOnlyList<string>? ReadStringArrayFromSchema(string? schemaJson, string propertyName)
    {
        if (string.IsNullOrWhiteSpace(schemaJson))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(schemaJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (string.Equals(prop.Name, propertyName, StringComparison.OrdinalIgnoreCase) &&
                    prop.Value.ValueKind == JsonValueKind.Array)
                {
                    var items = new List<string>();
                    foreach (var item in prop.Value.EnumerateArray())
                    {
                        if (item.ValueKind == JsonValueKind.String)
                        {
                            var val = item.GetString();
                            if (!string.IsNullOrWhiteSpace(val))
                            {
                                items.Add(val.Trim());
                            }
                        }
                    }

                    return items;
                }
            }
        }
        catch (JsonException)
        {
            // Якщо JSON схеми некоректний, застосовуємо базові правила валідації
        }

        return null;
    }

    public static string ValidateAndNormalizeLanguage(string? language, string? structureSchemaJson)
    {
        if (string.IsNullOrWhiteSpace(language))
        {
            throw new ArgumentException("Код мови (language) не може бути порожнім.");
        }

        var normalized = language.Trim().ToLowerInvariant();

        var schemaLanguages = ReadStringArrayFromSchema(structureSchemaJson, "allowedLanguages");
        var effectiveAllowedLanguages = schemaLanguages is { Count: > 0 }
            ? schemaLanguages
                .Select(l => l.Trim().ToLowerInvariant())
                .Where(l => SupportedLanguages.Contains(l, StringComparer.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList()
            : SupportedLanguages;

        if (!effectiveAllowedLanguages.Contains(normalized, StringComparer.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                $"Непідтримуваний код мови '{language.Trim()}'. Доступні мови: {string.Join(", ", effectiveAllowedLanguages)}.");
        }

        return normalized;
    }
}