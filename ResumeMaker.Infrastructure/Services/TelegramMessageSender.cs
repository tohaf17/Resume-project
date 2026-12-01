using Microsoft.Extensions.Options;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Application.Options;
using Telegram.Bot;

namespace ResumeMaker.Infrastructure.Services;

public class TelegramMessageSender : ITelegramMessageSender
{
    private readonly TelegramBotOptions _options;
    private ITelegramBotClient? _botClient;

    public TelegramMessageSender(IOptions<TelegramBotOptions> options)
    {
        _options = options.Value;
    }

    public async Task SendMessageAsync(long chatId, string text, CancellationToken cancellationToken = default)
    {
        _botClient ??= new TelegramBotClient(_options.Token);
        await _botClient.SendMessage(chatId, text, cancellationToken: cancellationToken);
    }
}
