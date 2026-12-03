using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using ResumeMaker.Application.DTOs.Export;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Infrastructure.Services;
using Xunit;

namespace ResumeMaker.Tests;

public sealed class DocxResumeGeneratorTests
{
    private static readonly byte[] SamplePngBytes = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

    [Fact]
    public async Task GenerateAsync_ShouldCreateValidDocx_WithCyrillicContentOrderedBlocksAndPhoto()
    {
        var generator = new DocxResumeGenerator();
        var snapshot = new ExportSnapshot
        {
            ResumeId = Guid.NewGuid(),
            TemplateId = Guid.NewGuid(),
            Title = "Іван Петренко — .NET Розробник",
            Language = "uk",
            FontFamily = "Arial",
            ColorScheme = "#2B579A",
            BlocksOrder = """["skills","experience","summary"]""",
            PhotoContentType = "image/png",
            ContentJson = """
            {
              "summary": "Досвід розробки розподілених систем на C# та ASP.NET Core.",
              "experience": [
                {
                  "position": "Senior Backend Engineer",
                  "company": "Tech Ukraine",
                  "description": "Проєктування мікросервісів та оптимізація БД."
                }
              ],
              "skills": ["C#", "ASP.NET Core", "Entity Framework", "OpenXML"]
            }
            """
        };

        await using var photoStream = new MemoryStream(SamplePngBytes);

        var docxBytes = await generator.GenerateAsync(snapshot, photoStream);

        Assert.NotNull(docxBytes);
        Assert.NotEmpty(docxBytes);

        using var resultStream = new MemoryStream(docxBytes);
        using var wordDoc = WordprocessingDocument.Open(resultStream, isEditable: false);

        var mainPart = wordDoc.MainDocumentPart;
        Assert.NotNull(mainPart);
        Assert.NotNull(mainPart!.Document?.Body);

        Assert.Single(mainPart.ImageParts);

        var fullText = string.Join("\n", mainPart.Document.Body!
            .Descendants<Text>()
            .Select(t => t.Text));

        Assert.Contains("Іван Петренко — .NET Розробник", fullText);
        Assert.Contains("Досвід розробки розподілених систем", fullText);
        Assert.Contains("Senior Backend Engineer", fullText);

        var skillsIndex = fullText.IndexOf("НАВИЧКИ", StringComparison.Ordinal);
        var expIndex = fullText.IndexOf("ДОСВІД РОБОТИ", StringComparison.Ordinal);
        var summaryIndex = fullText.IndexOf("ПРО СЕБЕ", StringComparison.Ordinal);

        Assert.True(skillsIndex >= 0 && expIndex > skillsIndex && summaryIndex > expIndex);
    }

    [Fact]
    public async Task GenerateAsync_WithoutPhoto_ShouldCreateValidDocx()
    {
        var generator = new DocxResumeGenerator();
        var snapshot = new ExportSnapshot
        {
            ResumeId = Guid.NewGuid(),
            Title = "John Doe",
            Language = "en",
            ContentJson = """{"summary": "Backend developer"}"""
        };

        var docxBytes = await generator.GenerateAsync(snapshot, photoStream: null);

        using var resultStream = new MemoryStream(docxBytes);
        using var wordDoc = WordprocessingDocument.Open(resultStream, isEditable: false);

        Assert.Empty(wordDoc.MainDocumentPart!.ImageParts);
        Assert.Contains("John Doe", wordDoc.MainDocumentPart.Document.Body!.InnerText);
    }
}