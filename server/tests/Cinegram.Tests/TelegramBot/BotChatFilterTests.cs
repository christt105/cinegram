using Telegram.Bot.Types.Enums;
using Xunit;
using Cinegram.TelegramBot;

namespace Cinegram.Tests.TelegramBot;

public class BotChatFilterTests
{
    [Theory]
    [InlineData(ChatType.Private, true)]
    [InlineData(ChatType.Group, false)]
    [InlineData(ChatType.Supergroup, false)]
    [InlineData(ChatType.Channel, false)]
    [InlineData(null, false)]
    public void Only_private_chats_are_handled(ChatType? chatType, bool accepted)
    {
        Assert.Equal(accepted, BotChatFilter.Accepts(chatType));
    }
}
