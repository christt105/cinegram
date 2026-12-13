using TL;
using Xunit;
using Cinegram.TelegramBot;

namespace Cinegram.Tests.TelegramBot;

public class TelegramErrorsTests
{
    [Theory]
    [InlineData(400, "ACCESS_TOKEN_INVALID", true)]
    [InlineData(401, "ACCESS_TOKEN_EXPIRED", true)]
    [InlineData(400, "API_ID_INVALID", true)]
    [InlineData(401, "USER_DEACTIVATED_BAN", true)]
    [InlineData(401, "AUTH_KEY_UNREGISTERED", false)]
    [InlineData(500, "INTERNAL", false)]
    [InlineData(420, "FLOOD_WAIT_X", false)]
    public void Only_a_rejected_token_or_api_id_counts_as_an_invalid_credential(int code, string message, bool invalid)
    {
        Assert.Equal(invalid, TelegramErrors.IsInvalidCredential(new RpcException(code, message)));
    }

    [Fact]
    public void Errors_are_found_inside_wrappers()
    {
        var wrapped = new AggregateException(new InvalidOperationException("login", new RpcException(401, "AUTH_KEY_UNREGISTERED")));

        Assert.True(TelegramErrors.IsUnauthorized(wrapped));
        Assert.False(TelegramErrors.IsUnauthorized(new TimeoutException()));
        Assert.False(TelegramErrors.IsInvalidCredential(new HttpRequestException("Network is unreachable")));
    }
}
