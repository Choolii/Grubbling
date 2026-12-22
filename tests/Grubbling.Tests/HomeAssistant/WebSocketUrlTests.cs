using Grubbling.HomeAssistant;
using Xunit;

namespace Grubbling.Tests.HomeAssistant;

public sealed class WebSocketUrlTests
{
    [Theory]
    [InlineData("http://ha.test:8123", "ws://ha.test:8123/api/websocket")]
    [InlineData("https://ha.example.com", "wss://ha.example.com/api/websocket")]
    [InlineData("https://ha.example.com/", "wss://ha.example.com/api/websocket")]
    [InlineData("http://192.168.1.10:8123/", "ws://192.168.1.10:8123/api/websocket")]
    public void For_UsesApiWebsocket_ForADirectAddress(string baseUrl, string expected)
    {
        var url = WebSocketUrl.For(baseUrl);

        Assert.Equal(expected, url.ToString());
    }

    [Theory]
    [InlineData("http://supervisor/core")]
    [InlineData("http://supervisor/core/")]
    public void For_UsesCoreWebsocket_ForTheSupervisorProxy(string baseUrl)
    {
        var url = WebSocketUrl.For(baseUrl);

        Assert.Equal("ws://supervisor/core/websocket", url.ToString());
    }

    [Fact]
    public void For_KeepsAPathPrefix_BeforeTheSocketPath()
    {
        var url = WebSocketUrl.For("http://ha.local/prefix");

        Assert.Equal("ws://ha.local/prefix/api/websocket", url.ToString());
    }

    [Theory]
    [InlineData("ftp://ha.test")]
    [InlineData("ws://ha.test")]
    [InlineData("ha.test:8123")]
    [InlineData("")]
    public void For_Throws_ForAnythingThatIsNotAnHttpAddress(string baseUrl)
    {
        Assert.Throws<InvalidOperationException>(() => WebSocketUrl.For(baseUrl));
    }
}
