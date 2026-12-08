using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Application.Options;
using Telegram.Bot;

namespace ResumeMaker.Infrastructure.Services;

public class TelegramMessageSender : ITelegramMessageSender
{
    private readonly TelegramBotOptions _options;
    private readonly IConfiguration? _configuration;
    private ITelegramBotClient? _botClient;

    public TelegramMessageSender(IOptions<TelegramBotOptions> options, IConfiguration? configuration = null)
    {
        _options = options.Value;
        _configuration = configuration;
    }

    public async Task SendMessageAsync(long chatId, string text, CancellationToken cancellationToken = default)
    {
        var resolvedToken = TelegramBotWorker.ResolveBotToken(_options, _configuration)
                            ?? throw new InvalidOperationException("TelegramBot:Token is not configured.");
        _botClient ??= new TelegramBotClient(resolvedToken);
        await _botClient.SendMessage(chatId, text, cancellationToken: cancellationToken);
    }
}
