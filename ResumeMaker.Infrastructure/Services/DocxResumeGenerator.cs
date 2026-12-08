using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using HtmlToOpenXml;
using Microsoft.Extensions.Configuration;
using Microsoft.Playwright;
using ResumeMaker.Application.DTOs.Export;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Domain.Entities;

namespace ResumeMaker.Infrastructure.Services;

public sealed class DocxResumeGenerator : IResumeDocumentGenerator
{
    private static readonly JsonSerializerOptions SafeJsJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.Default
    };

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
                photoDataUrl = $"data:{DetectImageMimeType(bytes)};base64,{Convert.ToBase64String(bytes)}";
            }
        }

        var resolvedFont = ResolveWordFontName(snapshot.FontFamily);

        var payload = new
        {
            templateId = snapshot.TemplateId,
            title = snapshot.Title,
            contentJson = string.IsNullOrWhiteSpace(snapshot.ContentJson) ? "{}" : snapshot.ContentJson,
            colorScheme = snapshot.ColorScheme,
            fontFamily = snapshot.FontFamily,
            language = snapshot.Language,
            blocksOrder = snapshot.BlocksOrder,
            photoUrl = photoDataUrl
        };

        var serializedPayload = JsonSerializer.Serialize(payload, SafeJsJsonOptions);

        string wordHtml;
        IBrowserContext? context = null;
        try
        {
            var browser = await PlaywrightBrowserProvider.GetBrowserAsync(cancellationToken);
            context = await browser.NewContextAsync(new BrowserNewContextOptions
            {
                ViewportSize = new ViewportSize { Width = 794, Height = 1123 },
                DeviceScaleFactor = 2
            });

            var page = await context.NewPageAsync();
            await page.AddInitScriptAsync($"window.__RESUME_PRINT_PAYLOAD__ = {serializedPayload};");

            await page.GotoAsync($"{_frontendBaseUrl}/print", new PageGotoOptions
            {
                WaitUntil = WaitUntilState.NetworkIdle,
                Timeout = 30_000
            });

            await page.WaitForSelectorAsync("[data-resume-ready='true']", new PageWaitForSelectorOptions
            {
                Timeout = 10_000
            });

            await page.EvaluateAsync("() => document.fonts ? document.fonts.ready : Promise.resolve()");

            wordHtml = await page.EvaluateAsync<string>(SerializeDomForWordScript, resolvedFont);
        }
        catch (PlaywrightException)
        {
            // Fallback для юніт-тестів та середовищ без встановленого Chromium або запущеного фронтенду
            wordHtml = BuildFallbackHtml(snapshot, photoDataUrl, resolvedFont);
        }
        finally
        {
            if (context is not null)
            {
                await context.CloseAsync();
            }
        }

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

    private static string BuildFallbackHtml(ExportSnapshot snapshot, string? photoDataUrl, string resolvedFont)
    {
        var isUk = string.Equals(snapshot.Language, "uk", StringComparison.OrdinalIgnoreCase);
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

        if (!string.IsNullOrWhiteSpace(snapshot.ContentJson))
        {
            try
            {
                using var doc = JsonDocument.Parse(snapshot.ContentJson);
                if (doc.RootElement.ValueKind == JsonValueKind.Object)
                {
                    var sections = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
                    foreach (var prop in doc.RootElement.EnumerateObject())
                    {
                        sections[prop.Name] = prop.Value;
                    }

                    var orderedKeys = new List<string>();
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

                    foreach (var key in orderedKeys)
                    {
                        if (!sections.TryGetValue(key, out var element))
                            continue;

                        var sectionTitle = GetSectionTitle(key, isUk);
                        sb.Append($"<p style=\"font-size:11pt;font-weight:bold;margin-top:10pt;\">{WebUtility.HtmlEncode(sectionTitle)}</p>");
                        AppendJsonSection(sb, element);
                    }
                }
            }
            catch (JsonException)
            {
                // Ігноруємо невалідний JSON контенту
            }
        }

        sb.Append("</div>");
        return sb.ToString();
    }

    private static string GetSectionTitle(string key, bool isUk) =>
        key.Trim().ToLowerInvariant() switch
        {
            "summary" => isUk ? "ПРО СЕБЕ" : "SUMMARY",
            "experience" => isUk ? "ДОСВІД РОБОТИ" : "EXPERIENCE",
            "skills" => isUk ? "НАВИЧКИ" : "SKILLS",
            "education" => isUk ? "ОСВІТА" : "EDUCATION",
            "languages" => isUk ? "МОВИ" : "LANGUAGES",
            "projects" => isUk ? "ПРОЄКТИ" : "PROJECTS",
            "certifications" => isUk ? "СЕРТИФІКАТИ" : "CERTIFICATIONS",
            _ => key.Trim().ToUpperInvariant()
        };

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

    private const string SerializeDomForWordScript = """
        (defaultFont) => {
            const root = document.querySelector('#resume-print-area')
                || document.querySelector('[data-resume-ready="true"]');
            if (!root) return '';

            const pxToPt = (pxStr) => {
                const n = parseFloat(pxStr);
                if (!n || Number.isNaN(n)) return '';
                return `${(n * 0.75).toFixed(1)}pt`;
            };

            // Універсальний парсер кольорів (підтримує oklch, lab, color(srgb), rgb, rgba, hex)
            const colorCanvas = document.createElement('canvas');
            colorCanvas.width = 1;
            colorCanvas.height = 1;
            const colorCtx = colorCanvas.getContext('2d', { willReadFrequently: true });
            const colorCache = new Map();

            const toHexColor = (cssColor) => {
                if (!cssColor || cssColor === 'transparent' || cssColor === 'rgba(0, 0, 0, 0)') return '';
                if (colorCache.has(cssColor)) return colorCache.get(cssColor);

                let result = '';
                if (colorCtx) {
                    colorCtx.clearRect(0, 0, 1, 1);
                    colorCtx.fillStyle = 'rgba(0, 0, 0, 0)';
                    colorCtx.fillStyle = cssColor;
                    colorCtx.fillRect(0, 0, 1, 1);
                    const data = colorCtx.getImageData(0, 0, 1, 1).data;
                    if (data[3] > 10) {
                        const r = data[0].toString(16).padStart(2, '0');
                        const g = data[1].toString(16).padStart(2, '0');
                        const b = data[2].toString(16).padStart(2, '0');
                        result = `#${r}${g}${b}`;
                    }
                } else if (cssColor.startsWith('#')) {
                    result = cssColor;
                }

                colorCache.set(cssColor, result);
                return result;
            };

            const resolveFont = (computedFont) => {
                const first = (computedFont || '').split(',')[0].replace(/['"]/g, '').trim();
                const webOnlyFonts = ['inter', 'roboto', 'ui-sans-serif', 'system-ui', 'sans-serif'];
                if (!first || first.startsWith('__') || first.startsWith('var(') || webOnlyFonts.includes(first.toLowerCase())) {
                    return defaultFont || 'Calibri';
                }
                return first;
            };

            const getPhotoInfo = (el) => {
                if (el.tagName === 'IMG') {
                    return { img: el, frame: el };
                }
                if (el.children.length === 1 && el.children[0].tagName === 'IMG') {
                    return { img: el.children[0], frame: el };
                }
                return null;
            };

            const rasterizeImage = (imgEl, frameEl) => {
                const rect = frameEl.getBoundingClientRect();
                let w = Math.max(1, Math.round(rect.width));
                let h = Math.max(1, Math.round(rect.height));

                const frameStyle = window.getComputedStyle(frameEl);
                const imgStyle = window.getComputedStyle(imgEl);
                const radiusStr = frameStyle.borderTopLeftRadius || imgStyle.borderTopLeftRadius || '0px';
                const isCircle = (radiusStr.includes('%') && parseFloat(radiusStr) >= 50)
                    || (parseFloat(radiusStr) >= Math.min(w, h) / 2 - 2);

                if (isCircle) {
                    const size = Math.min(w, h);
                    w = size;
                    h = size;
                }

                const radiusPx = isCircle
                    ? w / 2
                    : (radiusStr.includes('%')
                        ? (parseFloat(radiusStr) / 100) * Math.min(w, h)
                        : parseFloat(radiusStr) || 0);

                const borderWidth = parseFloat(frameStyle.borderTopWidth) || parseFloat(imgStyle.borderTopWidth) || 0;
                const borderColor = toHexColor(frameStyle.borderTopColor) || toHexColor(imgStyle.borderTopColor);

                const scale = 3;
                const canvas = document.createElement('canvas');
                canvas.width = w * scale;
                canvas.height = h * scale;
                const ctx = canvas.getContext('2d');
                if (!ctx) return null;

                ctx.scale(scale, scale);

                const drawRoundedPath = (inset) => {
                    const r = Math.max(0, Math.min(radiusPx - inset, (w - inset * 2) / 2, (h - inset * 2) / 2));
                    ctx.beginPath();
                    ctx.moveTo(inset + r, inset);
                    ctx.arcTo(w - inset, inset, w - inset, h - inset, r);
                    ctx.arcTo(w - inset, h - inset, inset, h - inset, r);
                    ctx.arcTo(inset, h - inset, inset, inset, r);
                    ctx.arcTo(inset, inset, w - inset, inset, r);
                    ctx.closePath();
                };

                ctx.save();
                if (radiusPx > 0) {
                    drawRoundedPath(0);
                    ctx.clip();
                }

                const nw = imgEl.naturalWidth || w;
                const nh = imgEl.naturalHeight || h;
                const targetRatio = w / h;
                const srcRatio = nw / nh;

                let sx = 0, sy = 0, sw = nw, sh = nh;
                if (srcRatio > targetRatio) {
                    sw = nh * targetRatio;
                    sx = (nw - sw) / 2;
                } else {
                    sh = nw / targetRatio;
                    sy = (nh - sh) / 2;
                }

                ctx.drawImage(imgEl, sx, sy, sw, sh, 0, 0, w, h);
                ctx.restore();

                if (borderWidth > 0 && borderColor) {
                    ctx.save();
                    drawRoundedPath(borderWidth / 2);
                    ctx.lineWidth = borderWidth;
                    ctx.strokeStyle = borderColor;
                    ctx.stroke();
                    ctx.restore();
                }

                const out = document.createElement('img');
                out.src = canvas.toDataURL('image/png');
                out.setAttribute('width', String(w));
                out.setAttribute('height', String(h));
                out.setAttribute('style', `width:${w}px;height:${h}px;`);
                return out;
            };

            const buildTextStyle = (cs) => {
                const styles = [];
                const textColor = toHexColor(cs.color) || '#111827';
                styles.push(`color:${textColor}`);
                styles.push(`font-family:${resolveFont(cs.fontFamily)}`);

                const fontSize = pxToPt(cs.fontSize);
                if (fontSize) styles.push(`font-size:${fontSize}`);

                if (cs.fontWeight && cs.fontWeight !== '400' && cs.fontWeight !== 'normal') {
                    styles.push(`font-weight:${cs.fontWeight}`);
                }
                if (cs.fontStyle === 'italic') styles.push('font-style:italic');
                return styles.join(';');
            };

            const buildBoxStyle = (el, options = {}) => {
                const cs = window.getComputedStyle(el);
                const styles = [buildTextStyle(cs)];

                if (!options.skipBg) {
                    const bgColor = toHexColor(cs.backgroundColor);
                    if (bgColor && bgColor !== '#ffffff') {
                        styles.push(`background-color:${bgColor}`);
                    }
                }

                if (cs.textAlign && cs.textAlign !== 'start' && cs.textAlign !== 'left') {
                    styles.push(`text-align:${cs.textAlign}`);
                }

                if (!options.skipSpacing) {
                    const mt = pxToPt(cs.marginTop);
                    const mb = pxToPt(cs.marginBottom);
                    const pt = pxToPt(cs.paddingTop);
                    const pb = pxToPt(cs.paddingBottom);
                    const pl = pxToPt(cs.paddingLeft);
                    const pr = pxToPt(cs.paddingRight);
                    if (mt && mt !== '0.0pt') styles.push(`margin-top:${mt}`);
                    if (mb && mb !== '0.0pt') styles.push(`margin-bottom:${mb}`);
                    if (pt && pt !== '0.0pt') styles.push(`padding-top:${pt}`);
                    if (pb && pb !== '0.0pt') styles.push(`padding-bottom:${pb}`);
                    if (pl && pl !== '0.0pt') styles.push(`padding-left:${pl}`);
                    if (pr && pr !== '0.0pt') styles.push(`padding-right:${pr}`);
                }

                if (!options.skipBorders) {
                    for (const side of ['top', 'bottom', 'left', 'right']) {
                        const bStyle = cs.getPropertyValue(`border-${side}-style`);
                        const bWidth = parseFloat(cs.getPropertyValue(`border-${side}-width`));
                        const bColor = toHexColor(cs.getPropertyValue(`border-${side}-color`));
                        if (bStyle && bStyle !== 'none' && bWidth > 0 && bColor) {
                            styles.push(`border-${side}:${Math.max(1, Math.round(bWidth))}px ${bStyle} ${bColor}`);
                        }
                    }
                }

                return styles.join(';');
            };

            const appendStyledChildren = (targetEl, sourceEl) => {
                const sourceCs = window.getComputedStyle(sourceEl);
                const textStyle = buildTextStyle(sourceCs);
                const isUppercase = sourceCs.textTransform === 'uppercase';

                for (const child of Array.from(sourceEl.childNodes)) {
                    if (child.nodeType === Node.TEXT_NODE) {
                        const rawTxt = child.textContent;
                        const txt = isUppercase && rawTxt ? rawTxt.toUpperCase() : rawTxt;
                        if (txt && txt.trim().length > 0) {
                            const span = document.createElement('span');
                            span.setAttribute('style', textStyle);
                            span.textContent = txt;
                            targetEl.appendChild(span);
                        } else if (txt) {
                            targetEl.appendChild(document.createTextNode(txt));
                        }
                    } else if (child.nodeType === Node.ELEMENT_NODE) {
                        const converted = convertNode(child, false);
                        if (converted) targetEl.appendChild(converted);
                    }
                }
            };

            const convertNode = (el, isRoot = false) => {
                const cs = window.getComputedStyle(el);
                if (cs.display === 'none' || cs.visibility === 'hidden') return null;
                if (el.tagName === 'svg' || el.tagName === 'SVG') return null;

                // Ігноруємо порожні декоративні елементи без тексту та зображень
                if (el.children.length === 0 && !(el.textContent || '').trim() && el.tagName !== 'IMG' && el.tagName !== 'BR') {
                    return null;
                }

                const photo = getPhotoInfo(el);
                if (photo) {
                    return rasterizeImage(photo.img, photo.frame);
                }

                const visibleChildren = Array.from(el.children).filter((child) => {
                    if (child.tagName === 'svg' || child.tagName === 'SVG') return false;
                    const cStyle = window.getComputedStyle(child);
                    const r = child.getBoundingClientRect();
                    return cStyle.display !== 'none' && cStyle.visibility !== 'hidden' && (r.width > 0 || r.height > 0);
                });

                const isFlexOrGrid = cs.display.includes('flex') || cs.display.includes('grid');

                // Бейджі навичок (flex-wrap)
                if (isFlexOrGrid && cs.flexWrap === 'wrap' && visibleChildren.length > 0 && visibleChildren.every((c) => c.children.length === 0)) {
                    const containerWidth = el.getBoundingClientRect().width;
                    const isNarrowSidebar = containerWidth > 0 && containerWidth < 300;

                    if (isNarrowSidebar) {
                        const listDiv = document.createElement('div');
                        listDiv.setAttribute('style', buildBoxStyle(el, { skipBg: true, skipSpacing: isRoot }));

                        visibleChildren.forEach((badge) => {
                            const itemP = document.createElement('p');
                            const badgeCs = window.getComputedStyle(badge);
                            itemP.setAttribute('style', `${buildTextStyle(badgeCs)};margin-bottom:3pt;`);
                            itemP.textContent = `• ${(badge.textContent || '').trim()}`;
                            listDiv.appendChild(itemP);
                        });
                        return listDiv;
                    }

                    const wrapP = document.createElement('p');
                    wrapP.setAttribute('style', buildBoxStyle(el, { skipBg: true, skipSpacing: isRoot }));

                    visibleChildren.forEach((badge, idx) => {
                        const span = document.createElement('span');
                        span.setAttribute('style', buildBoxStyle(badge));
                        span.textContent = badge.textContent || '';
                        wrapP.appendChild(span);
                        if (idx < visibleChildren.length - 1) {
                            wrapP.appendChild(document.createTextNode('  •  '));
                        }
                    });
                    return wrapP;
                }

                if (isFlexOrGrid && visibleChildren.length > 1) {
                    const rows = [];
                    for (const child of visibleChildren) {
                        const rect = child.getBoundingClientRect();
                        const existingRow = rows.find((r) =>
                            rect.top < r.bottom - 2 && rect.bottom > r.top + 2
                        );
                        if (existingRow) {
                            existingRow.items.push({ el: child, rect });
                            existingRow.top = Math.min(existingRow.top, rect.top);
                            existingRow.bottom = Math.max(existingRow.bottom, rect.bottom);
                        } else {
                            rows.push({
                                top: rect.top,
                                bottom: rect.bottom,
                                items: [{ el: child, rect }]
                            });
                        }
                    }

                    const hasHorizontalRow = rows.some((r) => r.items.length > 1);
                    if (hasHorizontalRow) {
                        const containerRect = el.getBoundingClientRect();
                        const table = document.createElement('table');
                        table.setAttribute('border', '0');
                        table.setAttribute('cellpadding', '0');
                        table.setAttribute('cellspacing', '0');
                        table.setAttribute('width', '100%');
                        table.setAttribute('style', buildBoxStyle(el, { skipSpacing: true }));

                        for (const row of rows) {
                            const tr = document.createElement('tr');
                            row.items.sort((a, b) => a.rect.left - b.rect.left);

                            row.items.forEach((item, colIdx) => {
                                const td = document.createElement('td');
                                const itemCs = window.getComputedStyle(item.el);
                                const cellPhoto = getPhotoInfo(item.el);
                                const cellBg = toHexColor(itemCs.backgroundColor);

                                if (cellBg && cellBg !== '#ffffff' && cellPhoto === null) {
                                    td.setAttribute('bgcolor', cellBg);
                                }

                                const widthPct = containerRect.width > 0
                                    ? Math.max(5, Math.round((item.rect.width / containerRect.width) * 100))
                                    : Math.floor(100 / row.items.length);

                                const isRightAligned = colIdx === row.items.length - 1
                                    && row.items.length === 2
                                    && (itemCs.textAlign === 'right'
                                        || cellPhoto !== null
                                        || item.rect.left > containerRect.left + containerRect.width * 0.55);

                                const tdStyles = [
                                    'vertical-align:top',
                                    `width:${widthPct}%`,
                                    isRightAligned ? 'text-align:right' : '',
                                    buildBoxStyle(item.el, {
                                        skipSpacing: true,
                                        skipBorders: cellPhoto !== null,
                                        skipBg: cellPhoto !== null
                                    })
                                ].filter(Boolean).join(';');

                                td.setAttribute('style', tdStyles);

                                if (cellPhoto) {
                                    const rasterized = rasterizeImage(cellPhoto.img, cellPhoto.frame);
                                    if (rasterized) td.appendChild(rasterized);
                                } else {
                                    appendStyledChildren(td, item.el);
                                }

                                tr.appendChild(td);
                            });

                            table.appendChild(tr);
                        }
                        return table;
                    }
                }

                // Не використовуємо H1-H4 і UL/LI без маркерів, щоб Word не додавав системні відступи та крапки
                const isHeading = ['H1', 'H2', 'H3', 'H4'].includes(el.tagName);
                const isUnstyledList = (el.tagName === 'UL' || el.tagName === 'OL') && cs.listStyleType === 'none';
                const isUnstyledListItem = el.tagName === 'LI' && cs.listStyleType === 'none';

                let tag = 'div';
                if (isHeading || isUnstyledListItem) {
                    tag = 'p';
                } else if (isUnstyledList) {
                    tag = 'div';
                } else if (['P', 'SPAN', 'STRONG', 'EM', 'B', 'I', 'UL', 'OL', 'LI', 'TABLE', 'TR', 'TD', 'TH', 'BR'].includes(el.tagName)) {
                    tag = el.tagName.toLowerCase();
                }

                const clone = document.createElement(tag);
                clone.setAttribute('style', buildBoxStyle(el, { skipSpacing: isRoot, skipBg: isRoot }));
                appendStyledChildren(clone, el);

                return clone;
            };

            const result = convertNode(root, true);
            return result ? result.outerHTML : '';
        }
        """;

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

    private static string DetectImageMimeType(byte[] bytes)
    {
        if (bytes.Length >= 8 &&
            bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
            return "image/png";

        if (bytes.Length >= 12 &&
            bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46 &&
            bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50)
            return "image/webp";

        return "image/jpeg";
    }
}