using System.Net;
using System.Text.Json.Nodes;
using Grubbling.HomeAssistant;
using Grubbling.Settings;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.HomeAssistant;

public sealed class AutomationAccessCheckTests
{
    const string CheckPath = "/api/config/automation/config/grubbling_access_check";
    const string OkJson = "{\"result\":\"ok\"}";
    const string ConfigJson = "{\"alias\":\"Grubbling access check\"}";
    const string NotFoundJson = "{\"message\":\"Resource not found\"}";

    [Fact]
    public async Task RunAsync_WritesReadsAndDeletes_InThatOrder()
    {
        var handler = HandlerFor(
            (HttpStatusCode.OK, OkJson),
            (HttpStatusCode.OK, ConfigJson),
            (HttpStatusCode.OK, OkJson),
            (HttpStatusCode.NotFound, NotFoundJson));
        var writtenBody = string.Empty;

        // The hook runs before the first answer, which is the write, so the body is still the one that was sent.
        handler.BeforeResponse = () =>
        {
            writtenBody = handler.Body;
            return Task.CompletedTask;
        };
        var check = CreateCheck(handler);

        var result = await check.RunAsync();

        Assert.True(result.Ok);
        Assert.Null(result.Step);
        Assert.Null(result.Error);
        Assert.Equal(
            ["POST " + CheckPath, "GET " + CheckPath, "DELETE " + CheckPath, "GET " + CheckPath],
            handler.Calls);
        AssertIsAccessCheckConfig(writtenBody);
    }

    [Fact]
    public async Task RunAsync_ReportsWriteAndNoAdminRights_WhenTheTokenIsForbidden()
    {
        var handler = HandlerFor((HttpStatusCode.Forbidden, "{\"message\":\"Forbidden\"}"));
        var check = CreateCheck(handler);

        var result = await check.RunAsync();

        Assert.False(result.Ok);
        Assert.Equal("write", result.Step);
        Assert.Contains("no admin rights", result.Error);
        Assert.DoesNotContain("test-token", result.Error);
    }

    [Fact]
    public async Task RunAsync_ReportsRefusedToken_WhenTheTokenIsUnauthorized()
    {
        var handler = HandlerFor((HttpStatusCode.Unauthorized, "{\"message\":\"401: Unauthorized\"}"));
        var check = CreateCheck(handler);

        var result = await check.RunAsync();

        Assert.False(result.Ok);
        Assert.Equal("write", result.Step);
        Assert.Contains("did not accept", result.Error);
    }

    [Fact]
    public async Task RunAsync_StillRemovesTheAutomation_WhenReadFails()
    {
        var handler = HandlerFor(
            (HttpStatusCode.OK, OkJson),
            (HttpStatusCode.InternalServerError, "boom"),
            (HttpStatusCode.OK, OkJson),
            (HttpStatusCode.NotFound, NotFoundJson));
        var check = CreateCheck(handler);

        var result = await check.RunAsync();

        Assert.False(result.Ok);
        Assert.Equal("read", result.Step);
        Assert.Contains("500", result.Error);
        Assert.Contains("DELETE " + CheckPath, handler.Calls);
    }

    [Fact]
    public async Task RunAsync_CountsNotFoundOnDeleteAsDone()
    {
        var handler = HandlerFor(
            (HttpStatusCode.OK, OkJson),
            (HttpStatusCode.OK, ConfigJson),
            (HttpStatusCode.NotFound, NotFoundJson),
            (HttpStatusCode.NotFound, NotFoundJson));
        var check = CreateCheck(handler);

        var result = await check.RunAsync();

        Assert.True(result.Ok);
    }

    [Fact]
    public async Task RunAsync_ReportsDelete_WhenTheAutomationIsStillThere()
    {
        var handler = HandlerFor(
            (HttpStatusCode.OK, OkJson),
            (HttpStatusCode.OK, ConfigJson),
            (HttpStatusCode.OK, OkJson),
            (HttpStatusCode.OK, ConfigJson));
        var check = CreateCheck(handler);

        var result = await check.RunAsync();

        Assert.False(result.Ok);
        Assert.Equal("delete", result.Step);
    }

    [Fact]
    public async Task RunAsync_StillRemovesTheAutomation_WhenCancelledDuringTheWrite()
    {
        var handler = HandlerFor(
            (HttpStatusCode.OK, OkJson),
            (HttpStatusCode.OK, OkJson),
            (HttpStatusCode.NotFound, NotFoundJson));
        using var cancel = new CancellationTokenSource();

        // Cancels while the write is on its way, so the write never gets an answer.
        handler.BeforeResponse = () =>
        {
            cancel.Cancel();
            throw new OperationCanceledException(cancel.Token);
        };
        var check = CreateCheck(handler);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => check.RunAsync(cancel.Token));

        Assert.Equal(
            ["POST " + CheckPath, "DELETE " + CheckPath, "GET " + CheckPath],
            handler.Calls);
    }

    [Fact]
    public async Task RunAsync_StillRemovesTheAutomation_WhenCancelledAfterTheWrite()
    {
        var handler = HandlerFor(
            (HttpStatusCode.OK, OkJson),
            (HttpStatusCode.OK, ConfigJson),
            (HttpStatusCode.OK, OkJson),
            (HttpStatusCode.NotFound, NotFoundJson));
        using var cancel = new CancellationTokenSource();

        // The write is answered by this first hook. The hook it sets up runs before the read, which cancels it.
        handler.BeforeResponse = () =>
        {
            handler.BeforeResponse = () =>
            {
                cancel.Cancel();
                throw new OperationCanceledException(cancel.Token);
            };
            return Task.CompletedTask;
        };
        var check = CreateCheck(handler);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => check.RunAsync(cancel.Token));

        Assert.Equal(
            ["POST " + CheckPath, "GET " + CheckPath, "DELETE " + CheckPath, "GET " + CheckPath],
            handler.Calls);
    }

    static void AssertIsAccessCheckConfig(string json)
    {
        var config = JsonNode.Parse(json)!.AsObject();

        Assert.Equal("Grubbling access check", config["alias"]?.GetValue<string>());
        Assert.Equal("single", config["mode"]?.GetValue<string>());
        Assert.Equal("event", config["triggers"]?[0]?["trigger"]?.GetValue<string>());
        Assert.Equal("grubbling_access_check", config["triggers"]?[0]?["event_type"]?.GetValue<string>());
        Assert.Empty(config["conditions"]!.AsArray());
        Assert.Empty(config["actions"]!.AsArray());
    }

    // One route for the check automation. Each answer is used in order, and the last one repeats.
    static FakeHttpHandler HandlerFor(params (HttpStatusCode Status, string Body)[] answers)
    {
        var routes = new Dictionary<string, FakeRoute>
        {
            [CheckPath] = new FakeRoute(answers)
        };

        return new FakeHttpHandler(HttpStatusCode.OK, "{}", routes);
    }

    static AutomationAccessCheck CreateCheck(FakeHttpHandler handler)
    {
        var settings = new GrubblingSettings
        {
            HomeAssistantUrl = "http://ha.test:8123",
            HomeAssistantToken = "test-token"
        };

        return new AutomationAccessCheck(new HomeAssistantClient(new HttpClient(handler), settings));
    }
}
