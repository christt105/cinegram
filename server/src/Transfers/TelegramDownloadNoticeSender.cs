using Telegram.Bot.Types.Enums;
using Cinegram.TelegramBot;

namespace Cinegram.Transfers;

public sealed class TelegramDownloadNoticeSender(WTelegram.Bot bot, TelegramOptions telegram) : IDownloadNoticeSender
{
    public async Task<int> SendAsync(string html) =>
        (await bot.SendMessage(telegram.OwnerUserId, html, ParseMode.Html)).MessageId;

    public Task EditAsync(int messageId, string html) =>
        bot.EditMessageText(telegram.OwnerUserId, messageId, html, ParseMode.Html);

    public Task DeleteAsync(int messageId) =>
        bot.DeleteMessages(telegram.OwnerUserId, new[] { messageId });
}
