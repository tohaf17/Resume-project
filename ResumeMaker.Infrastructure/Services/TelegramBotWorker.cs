using Microsoft.Extensions.Configuration;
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
    private readonly IConfiguration? _configuration;

    public static bool IsPollingActive { get; private set; }

    public TelegramBotWorker(
        IOptions<TelegramBotOptions> options,
        IServiceScopeFactory scopeFactory,
        ILogger<TelegramBotWorker> logger,
        ITelegramMessageSender? messageSender = null,
        IConfiguration? configuration = null)
    {
        _botOptions = options.Value;
        _configuration = configuration;
        var resolvedToken = ResolveBotToken(_botOptions, _configuration);
        if (!string.IsNullOrWhiteSpace(resolvedToken))
        {
            _botClient = new TelegramBotClient(resolvedToken);
        }

        _scopeFactory = scopeFactory;
        _logger = logger;
        _messageSender = messageSender;
    }

    public static string? ResolveBotToken(TelegramBotOptions? options, IConfiguration? configuration = null)
    {
        var candidates = new[]
        {
            options?.Token,
            configuration?["TelegramBot:Token"],
            configuration?["TelegramBot:BotToken"],
            configuration?["Telegram:BotToken"],
            configuration?["Telegram:Token"],
            configuration?["TELEGRAM_BOT_TOKEN"]
        };

        foreach (var candidate in candidates)
        {
            if (!string.IsNullOrWhiteSpace(candidate))
                return candidate.Trim();
        }

        return null;
    }

    public static bool IsTokenConfigured(TelegramBotOptions? options, IConfiguration? configuration = null) =>
        !string.IsNullOrWhiteSpace(ResolveBotToken(options, configuration));

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var resolvedToken = ResolveBotToken(_botOptions, _configuration);
        if (string.IsNullOrWhiteSpace(resolvedToken))
        {
            IsPollingActive = false;
            _logger.LogWarning("TelegramBot:Token is not configured; Telegram polling is disabled.");
            return;
        }

        _botClient ??= new TelegramBotClient(resolvedToken);

        var receiverOptions = new ReceiverOptions
        {
            AllowedUpdates = [UpdateType.Message]
        };

        try
        {
            await _botClient.SetMyCommands(
                [
                    new BotCommand { Command = "start", Description = "Отримати код входу" },
                    new BotCommand { Command = "admin", Description = "Вхід адміністратора за кодом" },
                    new BotCommand { Command = "help", Description = "Список команд бота" }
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

        _logger.LogInformation("Telegram бот запускається у відмовостійкому режимі Long Polling.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                try
                {
                    // Переконуємось, що активний webhook не блокує getUpdates
                    await _botClient.DeleteWebhook(dropPendingUpdates: false, cancellationToken: stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception webhookEx)
                {
                    _logger.LogWarning(webhookEx, "Не вдалося скинути webhook перед запуском polling.");
                }

                IsPollingActive = true;
                await _botClient.ReceiveAsync(
                    updateHandler: HandleUpdateAsync,
                    errorHandler: HandleErrorAsync,
                    receiverOptions: receiverOptions,
                    cancellationToken: stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Цикл Telegram Long Polling зупинився; повторний запуск через 3 с.");
            }
            finally
            {
                IsPollingActive = false;
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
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
                client.SendMessage(targetChatId, messageText, cancellationToken: token),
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

        if (trimmed.Equals("/help", StringComparison.OrdinalIgnoreCase))
        {
            await sendAsync(
                chatId,
                "Команди Resume Maker Assistant:\n/start — вхід на сайт (перейдіть за посиланням із форми входу)\n/admin <пароль> — одноразове посилання для входу адміністратора",
                ct);
            return;
        }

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

        try
        {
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
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Не вдалося видати OTP-код для Telegram chat {ChatId}.", chatId);
            await sendAsync(
                chatId,
                "Тимчасова помилка сервера авторизації. Спробуйте ще раз.",
                ct);
        }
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
