using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.Extensions.Configuration;
using Microsoft.Playwright;
using ResumeMaker.Application.DTOs.Export;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Domain.Entities;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace ResumeMaker.Infrastructure.Services;

public sealed class PdfResumeDocumentGenerator : IResumeDocumentGenerator, IAsyncDisposable
{
    private static readonly JsonSerializerOptions SafeJsJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.Default
    };

    private static readonly SemaphoreSlim BrowserLock = new(1, 1);
    private static IPlaywright? _playwright;
    private static IBrowser? _browser;

    private readonly string _frontendBaseUrl;

    public PdfResumeDocumentGenerator(IConfiguration configuration)
    {
        _frontendBaseUrl = (configuration["Frontend:BaseUrl"]
                            ?? configuration["FrontendUrl"]
                            ?? "http://localhost:3000").TrimEnd('/');
    }

    public ExportFormat Format => ExportFormat.Pdf;

    public async Task<byte[]> GenerateAsync(
        ExportSnapshot snapshot,
        Stream? photoStream,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string? photoDataUrl = null;
        if (photoStream is not null)
        {
            await using var ms = new MemoryStream();
            await photoStream.CopyToAsync(ms, cancellationToken);
            if (ms.Length > 0)
            {
                var bytes = ms.ToArray();
                var mimeType = DetectImageMimeType(bytes);
                photoDataUrl = $"data:{mimeType};base64,{Convert.ToBase64String(bytes)}";
            }
        }

        var payload = new
        {
            title = snapshot.Title,
            contentJson = string.IsNullOrWhiteSpace(snapshot.ContentJson) ? "{}" : snapshot.ContentJson,
            colorScheme = snapshot.ColorScheme,
            fontFamily = snapshot.FontFamily,
            language = snapshot.Language,
            blocksOrder = snapshot.BlocksOrder,
            photoUrl = photoDataUrl
        };

        var serializedPayload = JsonSerializer.Serialize(payload, SafeJsJsonOptions);
        var browser = await GetOrCreateBrowserAsync(cancellationToken);
        var context = await browser.NewContextAsync(new BrowserNewContextOptions
        {
            ViewportSize = new ViewportSize { Width = 794, Height = 1123 },
            DeviceScaleFactor = 2
        });

        try
        {
            var page = await context.NewPageAsync();

            await page.AddInitScriptAsync($"window.__RESUME_PRINT_PAYLOAD__ = {serializedPayload};");

            var printUrl = $"{_frontendBaseUrl}/print";
            await page.GotoAsync(printUrl, new PageGotoOptions
            {
                WaitUntil = WaitUntilState.NetworkIdle,
                Timeout = 30_000
            });

            cancellationToken.ThrowIfCancellationRequested();

            // Чекаємо, поки React відрендерить обраний шаблон резюме
            await page.WaitForSelectorAsync("[data-resume-ready='true']", new PageWaitForSelectorOptions
            {
                Timeout = 10_000
            });

            // Дочікуємося завантаження веб-шрифтів (Inter, Roboto тощо)
            await page.EvaluateAsync("() => document.fonts ? document.fonts.ready : Promise.resolve()");

            return await page.PdfAsync(new PagePdfOptions
            {
                Format = "A4",
                PrintBackground = true,
                Margin = new Margin
                {
                    Top = "12mm",
                    Bottom = "12mm",
                    Left = "12mm",
                    Right = "12mm"
                }
            });
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    private static async Task<IBrowser> GetOrCreateBrowserAsync(CancellationToken cancellationToken)
    {
        if (_browser is { IsConnected: true })
        {
            return _browser;
        }

        await BrowserLock.WaitAsync(cancellationToken);
        try
        {
            if (_browser is { IsConnected: true })
            {
                return _browser;
            }

            _playwright ??= await Playwright.CreateAsync();
            _browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
            {
                Headless = true
            });

            return _browser;
        }
        finally
        {
            BrowserLock.Release();
        }
    }

    private static string DetectImageMimeType(byte[] bytes)
    {
        if (bytes.Length >= 8 &&
            bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
        {
            return "image/png";
        }

        if (bytes.Length >= 12 &&
            bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46 &&
            bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50)
        {
            return "image/webp";
        }

        return "image/jpeg";
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}