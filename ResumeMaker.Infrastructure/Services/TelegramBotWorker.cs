using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ResumeMaker.Application.Interfaces;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Application.Options;
using Telegram.Bot;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace ResumeMaker.Infrastructure.Services;

public class TelegramBotWorker : BackgroundService
{
    private ITelegramBotClient? _botClient;
    private readonly TelegramBotOptions _botOptions;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<TelegramBotWorker> _logger;
    private readonly ITelegramMessageSender? _messageSender;

    public TelegramBotWorker(
        IOptions<TelegramBotOptions> options,
        IServiceScopeFactory scopeFactory,
        ILogger<TelegramBotWorker> logger,
        ITelegramMessageSender? messageSender = null)
    {
        _botOptions = options.Value;
        if (!string.IsNullOrWhiteSpace(_botOptions.Token))
        {
            _botClient = new TelegramBotClient(_botOptions.Token);
        }

        _scopeFactory = scopeFactory;
        _logger = logger;
        _messageSender = messageSender;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (string.IsNullOrWhiteSpace(_botOptions.Token))
        {
            _logger.LogWarning("TelegramBot:Token is not configured; Telegram polling is disabled.");
            return;
        }

        _botClient ??= new TelegramBotClient(_botOptions.Token);

        var receiverOptions = new ReceiverOptions
        {
            AllowedUpdates = [UpdateType.Message]
        };

        try
        {
            await _botClient.SetMyCommands(
                [
                    new BotCommand { Command = "start", Description = "Отримати код входу" },
                    new BotCommand { Command = "admin", Description = "Вхід адміністратора за кодом" }
                ],
                cancellationToken: stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Не вдалося зареєструвати меню команд Telegram-бота.");
        }

        _botClient.StartReceiving(
            updateHandler: HandleUpdateAsync,
            errorHandler: HandleErrorAsync,
            receiverOptions: receiverOptions,
            cancellationToken: stoppingToken);

        _logger.LogInformation("Telegram бот успішно запущений у режимі Long Polling.");

        await Task.Delay(Timeout.Infinite, stoppingToken);
    }

    private async Task HandleUpdateAsync(ITelegramBotClient client, Update update, CancellationToken ct)
    {
        if (update.Message?.Text is not { } text)
            return;

        await HandleMessageCoreAsync(
            update.Message.Chat.Id,
            text,
            update.Message.From?.Username,
            (targetChatId, messageText, token) =>
                _messageSender is not null
                    ? _messageSender.SendMessageAsync(targetChatId, messageText, token)
                    : client.SendMessage(targetChatId, messageText, cancellationToken: token),
            ct);
    }

    public Task HandleMessageAsync(long chatId, string? text, string? telegramUsername, CancellationToken ct = default)
    {
        if (_messageSender is null)
            throw new InvalidOperationException("ITelegramMessageSender is not configured.");

        return HandleMessageCoreAsync(
            chatId,
            text,
            telegramUsername,
            _messageSender.SendMessageAsync,
            ct);
    }

    private async Task HandleMessageCoreAsync(
        long chatId,
        string? text,
        string? telegramUsername,
        Func<long, string, CancellationToken, Task> sendAsync,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;

        var trimmed = NormalizeCommandText(text);

        if (trimmed.Equals("/admin", StringComparison.OrdinalIgnoreCase))
        {
            await sendAsync(chatId, "Введіть команду у форматі: /admin <код доступу>", ct);
            return;
        }

        if (trimmed.StartsWith("/admin ", StringComparison.OrdinalIgnoreCase))
        {
            var seed = trimmed["/admin ".Length..].Trim();
            try
            {
                using var adminScope = _scopeFactory.CreateScope();
                var adminAuthService = adminScope.ServiceProvider.GetRequiredService<IAdminAuthService>();
                var (loginUrl, token, error) = await adminAuthService.IssueTelegramMagicLinkAsync(
                    seed, chatId, telegramUsername, ct);

                if (!string.IsNullOrWhiteSpace(error) || string.IsNullOrWhiteSpace(loginUrl))
                {
                    await sendAsync(chatId, error ?? "Не вдалося створити посилання для входу адміністратора.", ct);
                    return;
                }

                await sendAsync(
                    chatId,
                    $"Тимчасове посилання для входу в адмін-панель (дійсне 10 хв):\n{loginUrl}\n\nОдноразовий токен:\n{token}",
                    ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Не вдалося обробити команду /admin для Telegram chat {ChatId}.", chatId);
                await sendAsync(
                    chatId,
                    "Не вдалося створити посилання адміністратора. Перевірте конфігурацію та спробуйте ще раз.",
                    ct);
            }
            return;
        }

        if (!trimmed.StartsWith("/start ", StringComparison.OrdinalIgnoreCase))
        {
            if (trimmed.Equals("/start", StringComparison.OrdinalIgnoreCase))
            {
                await sendAsync(chatId, "Для входу перейдіть за посиланням із сайту Resume Maker.", ct);
            }
            return;
        }

        var payload = trimmed["/start ".Length..].Trim();
        if (!Guid.TryParse(payload, out var requestId))
        {
            await sendAsync(chatId, "Заявка недійсна або прострочена. Спробуйте знову на сайті.", ct);
            return;
        }

        using var scope = _scopeFactory.CreateScope();
        var authService = scope.ServiceProvider.GetRequiredService<ITelegramAuthService>();

        var otpCode = await authService.IssueCodeAsync(requestId, telegramUsername, chatId, ct);

        if (otpCode is null)
        {
            await sendAsync(
                chatId,
                "Заявка недійсна або прострочена. Спробуйте знову на сайті.",
                ct);
            return;
        }

        await sendAsync(
            chatId,
            $"Ваш код підтвердження: {otpCode}. Введіть його на сайті протягом 5 хвилин.",
            ct);
    }

    private Task HandleErrorAsync(ITelegramBotClient client, Exception exception, CancellationToken ct)
    {
        _logger.LogError(exception, "Помилка під час роботи Telegram-бота.");
        return Task.CompletedTask;
    }

    private static string NormalizeCommandText(string text)
    {
        var trimmed = text.Trim();
        var separatorIndex = trimmed.IndexOf(' ');
        var command = separatorIndex >= 0 ? trimmed[..separatorIndex] : trimmed;
        var arguments = separatorIndex >= 0 ? trimmed[(separatorIndex + 1)..].Trim() : string.Empty;

        var mentionIndex = command.IndexOf('@');
        if (mentionIndex >= 0)
            command = command[..mentionIndex];

        return string.IsNullOrWhiteSpace(arguments) ? command : $"{command} {arguments}";
    }
}
