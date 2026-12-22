using System.Net;
using Grubbling.Tests.Fakes;
using Grubbling.Web;
using Xunit;

namespace Grubbling.Tests.Web;

// Who may open the page and its API when Grubbling runs as an add-on.
public sealed class PageGuardTests
{
    [Theory]
    [InlineData("172.30.32.2")]
    [InlineData("::ffff:172.30.32.2")]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    public void Ingress_AndTheAddonItself_GetIn(string caller)
    {
        Assert.True(PageGuard.IsAllowed(IPAddress.Parse(caller), "/api/status"));
    }

    [Theory]
    [InlineData("172.30.33.5")]
    [InlineData("172.30.32.1")]
    [InlineData("192.168.1.20")]
    public void AnyoneElse_IsRefused(string caller)
    {
        Assert.False(PageGuard.IsAllowed(IPAddress.Parse(caller), "/api/status"));
    }

    [Fact]
    public void AnUnknownCaller_IsRefused()
    {
        Assert.False(PageGuard.IsAllowed(null, "/api/status"));
    }

    [Fact]
    public void OnlyTheHealthPath_IsOpenForTheWatchdog()
    {
        var caller = IPAddress.Parse("172.30.32.1");

        Assert.True(PageGuard.IsAllowed(caller, "/health"));
        Assert.False(PageGuard.IsAllowed(caller, "/health/ready"));
    }

    // The guard runs in the real pipeline. The test server names no caller, so the guard sees an unknown one.
    [Fact]
    public async Task InTheApp_TheApiIsRefused_AndHealthAnswers()
    {
        await using var app = new GrubblingAppFactory(HttpStatusCode.OK, "[]") { ChangeSettings = settings => settings.OnlyIngress = true };
        using var client = app.CreateClient();

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/status")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
    }
}
