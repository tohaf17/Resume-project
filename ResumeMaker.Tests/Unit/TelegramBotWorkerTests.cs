using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Application.Options;
using ResumeMaker.Infrastructure.Services;
using Xunit;

namespace ResumeMaker.Tests.Unit;

public class TelegramBotWorkerTests
{
    private readonly Mock<ITelegramMessageSender> _messageSenderMock = new();
    private readonly Mock<ITelegramAuthService> _authServiceMock = new();
    private readonly TelegramBotWorker _worker;

    public TelegramBotWorkerTests()
    {
        var serviceProviderMock = new Mock<IServiceProvider>();
        serviceProviderMock
            .Setup(sp => sp.GetService(typeof(ITelegramAuthService)))
            .Returns(_authServiceMock.Object);

        var scopeMock = new Mock<IServiceScope>();
        scopeMock.SetupGet(s => s.ServiceProvider).Returns(serviceProviderMock.Object);

        var scopeFactoryMock = new Mock<IServiceScopeFactory>();
        scopeFactoryMock.Setup(f => f.CreateScope()).Returns(scopeMock.Object);

        _worker = new TelegramBotWorker(
            Options.Create(new TelegramBotOptions { Username = "test_bot", Token = string.Empty }),
            scopeFactoryMock.Object,
            NullLogger<TelegramBotWorker>.Instance,
            _messageSenderMock.Object);
    }

    // TC-001: Bot /start {requestId} issues OTP and sends message containing the 6-digit code.
    [Fact]
    public async Task HandleMessageAsync_WhenValidStartCommandAndOtpIssued_SendsConfirmationCode()
    {
        // Arrange
        var requestId = Guid.NewGuid();
        const long chatId = 123456789L;
        _authServiceMock
            .Setup(s => s.IssueCodeAsync(requestId, "ivan_dev", chatId, It.IsAny<CancellationToken>()))
            .ReturnsAsync("482913");

        // Act
        await _worker.HandleMessageAsync(chatId, $"/start {requestId}", "ivan_dev");

        // Assert
        _messageSenderMock.Verify(
            m => m.SendMessageAsync(
                chatId,
                It.Is<string>(msg => msg.Contains("482913", StringComparison.Ordinal)),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task HandleMessageAsync_WhenStartCommandContainsBotMention_StillIssuesOtp()
    {
        var requestId = Guid.NewGuid();
        const long chatId = 123456789L;
        _authServiceMock
            .Setup(s => s.IssueCodeAsync(requestId, "ivan_dev", chatId, It.IsAny<CancellationToken>()))
            .ReturnsAsync("482913");

        await _worker.HandleMessageAsync(chatId, $"/start@test_bot {requestId}", "ivan_dev");

        _authServiceMock.Verify(
            s => s.IssueCodeAsync(requestId, "ivan_dev", chatId, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // TC-002 / TC-003: Bot /start {requestId} when request is expired or missing sends invalid/expired notice.
    [Fact]
    public async Task HandleMessageAsync_WhenIssueCodeReturnsNull_SendsExpiredOrInvalidMessage()
    {
        // Arrange
        var requestId = Guid.NewGuid();
        const long chatId = 123456789L;
        _authServiceMock
            .Setup(s => s.IssueCodeAsync(requestId, "ivan_dev", chatId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((string?)null);

        // Act
        await _worker.HandleMessageAsync(chatId, $"/start {requestId}", "ivan_dev");

        // Assert
        _messageSenderMock.Verify(
            m => m.SendMessageAsync(
                chatId,
                "Заявка недійсна або прострочена. Спробуйте знову на сайті.",
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task HandleMessageAsync_WhenPayloadIsNotGuid_SendsInvalidMessageWithoutCallingAuthService()
    {
        // Arrange
        const long chatId = 123456789L;

        // Act
        await _worker.HandleMessageAsync(chatId, "/start invalid-guid", "ivan_dev");

        // Assert
        _authServiceMock.Verify(
            s => s.IssueCodeAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<long>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _messageSenderMock.Verify(
            m => m.SendMessageAsync(
                chatId,
                "Заявка недійсна або прострочена. Спробуйте знову на сайті.",
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task HandleMessageAsync_WhenBareStartCommand_SendsSiteInstructions()
    {
        // Arrange
        const long chatId = 123456789L;

        // Act
        await _worker.HandleMessageAsync(chatId, "/start", "ivan_dev");

        // Assert
        _messageSenderMock.Verify(
            m => m.SendMessageAsync(
                chatId,
                "Для входу перейдіть за посиланням із сайту Resume Maker.",
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("hello")]
    public async Task HandleMessageAsync_WhenTextIsNullOrUnrelated_NeverSendsMessage(string? text)
    {
        // Arrange
        const long chatId = 123456789L;

        // Act
        await _worker.HandleMessageAsync(chatId, text, "ivan_dev");

        // Assert
        _messageSenderMock.Verify(
            m => m.SendMessageAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }
}
