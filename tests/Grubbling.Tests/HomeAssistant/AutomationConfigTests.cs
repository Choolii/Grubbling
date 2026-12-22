using System.Net;
using System.Text.Json.Nodes;
using Grubbling.HomeAssistant;
using Grubbling.Settings;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.HomeAssistant;

public sealed class AutomationConfigTests
{
    const string CheckPath = "/api/config/automation/config/grubbling_access_check";

    const string ConfigJson = """
        {
          "alias": "Grubbling access check",
          "mode": "single"
        }
        """;

    [Fact]
    public async Task GetAutomationConfigAsync_ReadsTheConfigOfThatId()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, ConfigJson);
        var client = CreateClient(handler);

        var config = await client.GetAutomationConfigAsync("grubbling_access_check");

        Assert.Equal("GET", handler.Method);
        Assert.Equal(CheckPath, handler.Path);
        Assert.Equal("Grubbling access check", config?["alias"]?.GetValue<string>());
    }

    [Fact]
    public async Task GetAutomationConfigAsync_ReturnsNull_WhenThereIsNoSuchAutomation()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.NotFound, "{\"message\":\"Resource not found\"}");
        var client = CreateClient(handler);

        var config = await client.GetAutomationConfigAsync("grubbling_access_check");

        Assert.Null(config);
    }

    [Fact]
    public async Task GetAutomationConfigAsync_Throws_WhenA404IsNotHomeAssistantsNotFound()
    {
        // Only Home Assistant's own "Resource not found" means the automation is missing. Any other 404 is an error.
        var handler = new FakeHttpHandler(HttpStatusCode.NotFound, "{\"message\":\"Not Found\"}");
        var client = CreateClient(handler);

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAutomationConfigAsync("grubbling_access_check"));

        Assert.Equal(HttpStatusCode.NotFound, error.StatusCode);
    }

    [Fact]
    public async Task SaveAutomationConfigAsync_PostsTheConfigAsBody()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, "{\"result\":\"ok\"}");
        var client = CreateClient(handler);
        var config = new JsonObject { ["alias"] = "Grubbling access check" };

        await client.SaveAutomationConfigAsync("grubbling_access_check", config);

        Assert.Equal("POST", handler.Method);
        Assert.Equal(CheckPath, handler.Path);
        Assert.Contains("\"alias\":\"Grubbling access check\"", handler.Body);
    }

    [Fact]
    public async Task SaveAutomationConfigAsync_ThrowsWithStatus_WhenTheTokenIsForbidden()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.Forbidden, "{\"message\":\"Forbidden\"}");
        var client = CreateClient(handler);

        var error = await Assert.ThrowsAsync<HttpRequestException>(
            () => client.SaveAutomationConfigAsync("grubbling_access_check", new JsonObject()));

        Assert.Equal(HttpStatusCode.Forbidden, error.StatusCode);
    }

    [Fact]
    public async Task DeleteAutomationConfigAsync_CallsDeleteOnThatId()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, "{\"result\":\"ok\"}");
        var client = CreateClient(handler);

        await client.DeleteAutomationConfigAsync("grubbling_access_check");

        Assert.Equal("DELETE", handler.Method);
        Assert.Equal(CheckPath, handler.Path);
    }

    [Fact]
    public async Task DeleteAutomationConfigAsync_CountsNotFoundAsDone()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.NotFound, "{\"message\":\"Resource not found\"}");
        var client = CreateClient(handler);

        await client.DeleteAutomationConfigAsync("grubbling_access_check");

        Assert.Equal("DELETE", handler.Method);
    }

    [Fact]
    public async Task AutomationConfigCalls_KeepTheSupervisorBasePath_InTheAddon()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, ConfigJson);
        var client = CreateClient(handler, url: AddonOptions.SupervisorUrl);

        await client.GetAutomationConfigAsync("grubbling_access_check");

        Assert.Equal("/core" + CheckPath, handler.Path);
    }

    static HomeAssistantClient CreateClient(FakeHttpHandler handler, string url = "http://ha.test:8123")
    {
        var settings = new GrubblingSettings
        {
            HomeAssistantUrl = url,
            HomeAssistantToken = "test-token"
        };

        return new HomeAssistantClient(new HttpClient(handler), settings);
    }
}
