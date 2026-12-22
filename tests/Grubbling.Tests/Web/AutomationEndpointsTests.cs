using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Web;

public sealed class AutomationEndpointsTests
{
    const string CheckPath = "/api/automations/access-check";
    const string AutomationPath = "/api/config/automation/config/grubbling_access_check";

    [Fact]
    public async Task AccessCheck_ReturnsOk_WhenTheCheckPasses()
    {
        var routes = new Dictionary<string, FakeRoute>
        {
            [AutomationPath] = new FakeRoute(
                (HttpStatusCode.OK, "{\"result\":\"ok\"}"),
                (HttpStatusCode.OK, "{\"alias\":\"Grubbling access check\"}"),
                (HttpStatusCode.OK, "{\"result\":\"ok\"}"),
                (HttpStatusCode.NotFound, "{\"message\":\"Resource not found\"}"))
        };
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]", routes);
        using var client = factory.CreateClient();

        var response = await client.PostAsync(CheckPath, null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.GetProperty("ok").GetBoolean());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("step").ValueKind);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("error").ValueKind);
    }

    [Fact]
    public async Task AccessCheck_ReturnsTheFailedStep_WithStatus200_WhenTheTokenIsForbidden()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.Forbidden, "{\"message\":\"Forbidden\"}");
        using var client = factory.CreateClient();

        var response = await client.PostAsync(CheckPath, null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(body.GetProperty("ok").GetBoolean());
        Assert.Equal("write", body.GetProperty("step").GetString());
        Assert.Contains("no admin rights", body.GetProperty("error").GetString());
    }
}
