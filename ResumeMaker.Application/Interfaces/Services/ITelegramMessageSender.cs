namespace ResumeMaker.Application.Interfaces.Services;

public interface ITelegramMessageSender
{
    Task SendMessageAsync(long chatId, string text, CancellationToken cancellationToken = default);
}
