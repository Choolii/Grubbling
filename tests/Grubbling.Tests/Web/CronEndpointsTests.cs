using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.Llm;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Web;

// The cron preview and the AI's help with it, over HTTP. The fake home is in Europe/Stockholm, and the morning is a Friday at 06:30.
public sealed class CronEndpointsTests
{
    const string Bad = """{"cron":"0 7 * * 9","explanation":"Daily at seven.","problem":null}""";

    const string Weekdays = """{"cron":"0 7 * * 1-5","explanation":"Weekdays at 07:00.","problem":null}""";

    [Fact]
    public async Task Preview_ShowsTheNextFiveRunsInLocalTime()
    {
        await using var rig = new AgentRig();
        using var client = rig.App.CreateClient();

        var body = await Preview(client, "0 7 * * *");

        Assert.True(body.GetProperty("ok").GetBoolean());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("problem").ValueKind);
        var runs = body.GetProperty("nextRuns").EnumerateArray().ToList();
        Assert.Equal(5, runs.Count);
        Assert.Equal("2026-11-06 07:00", runs[0].GetProperty("local").GetString());
        Assert.Equal("today 07:00", runs[0].GetProperty("words").GetString());
        Assert.Equal("tomorrow 07:00", runs[1].GetProperty("words").GetString());
    }

    [Fact]
    public async Task Preview_CountsTheRunsOfADay()
    {
        await using var rig = new AgentRig();
        using var client = rig.App.CreateClient();

        var body = await Preview(client, "*/15 * * * *");

        Assert.Equal(96, body.GetProperty("perDay").GetInt32());
    }

    // A bad expression is an answer, not an error: the page shows the reason under the field.
    [Fact]
    public async Task Preview_OfABadExpression_IsNotOk_WithTheReason()
    {
        await using var rig = new AgentRig();
        using var client = rig.App.CreateClient();

        var response = await client.GetAsync("/api/agents/cron/preview?expression=sometimes");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(body.GetProperty("ok").GetBoolean());
        Assert.StartsWith("This is not a cron expression: ", body.GetProperty("problem").GetString());
        Assert.Empty(body.GetProperty("nextRuns").EnumerateArray());
    }

    // Without the home's zone the times would be wrong, so the preview waits.
    [Fact]
    public async Task Preview_WithoutTheHomesZone_Is503()
    {
        await using var app = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = app.CreateClient();

        var response = await client.GetAsync("/api/agents/cron/preview?expression=0%207%20*%20*%20*");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task Suggest_AGoodAnswer_IsReturnedWithItsPreview()
    {
        await using var rig = new AgentRig();
        rig.Replies(FakeLlm.Completions(Weekdays));
        using var client = rig.App.CreateClient();

        var body = await Suggest(client, "Weekdays at seven in the morning");

        Assert.Equal("0 7 * * 1-5", body.GetProperty("cron").GetString());
        Assert.Equal("Weekdays at 07:00.", body.GetProperty("explanation").GetString());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("problem").ValueKind);
        Assert.True(body.GetProperty("preview").GetProperty("ok").GetBoolean());
    }

    // The first answer has a day of the week that does not exist. The AI is asked once more, with the reason, and the
    // second answer is the one returned.
    [Fact]
    public async Task Suggest_ABadExpression_IsRetriedOnceWithTheReason()
    {
        await using var rig = new AgentRig();
        rig.Replies(FakeLlm.Completions(Bad, Weekdays));
        using var client = rig.App.CreateClient();

        var body = await Suggest(client, "Weekdays at seven");

        Assert.Equal("0 7 * * 1-5", body.GetProperty("cron").GetString());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("problem").ValueKind);
        Assert.Equal(2, rig.App.LlmHandler.Calls.Count);
        var messages = rig.LastRequest().GetProperty("messages").EnumerateArray().ToList();
        Assert.StartsWith("Your expression could not be used: This is not a cron expression: ", messages[^1].GetProperty("content").GetString());
    }

    // When the second answer is still not cron, the reason is returned with the expression, so the user can see it.
    [Fact]
    public async Task Suggest_BadTwice_ReturnsTheReasonAndNoPreview()
    {
        await using var rig = new AgentRig();
        rig.Replies(FakeLlm.Completions(Bad, Bad));
        using var client = rig.App.CreateClient();

        var body = await Suggest(client, "Weekdays at seven");

        Assert.StartsWith("This is not a cron expression: ", body.GetProperty("problem").GetString());
        Assert.False(body.GetProperty("preview").GetProperty("ok").GetBoolean());
    }

    [Fact]
    public async Task Suggest_TheAiSaysItCannot_ReturnsItsReasonAndNoCron()
    {
        await using var rig = new AgentRig();
        rig.Replies(FakeLlm.Completions("""{"cron":null,"explanation":"","problem":"It depends on the weather."}"""));
        using var client = rig.App.CreateClient();

        var body = await Suggest(client, "When it is sunny");

        Assert.Equal(JsonValueKind.Null, body.GetProperty("cron").ValueKind);
        Assert.Equal("It depends on the weather.", body.GetProperty("problem").GetString());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("preview").ValueKind);
        Assert.Single(rig.App.LlmHandler.Calls);
    }

    [Fact]
    public async Task Suggest_WithoutAnAi_Is409WithTheUsualMessage()
    {
        await using var rig = new AgentRig();
        var providers = rig.Get<ProviderStore>();
        var model = await providers.GetForJobAsync(AiJob.Draft);
        await providers.DeleteModelAsync(model!.Id);
        using var client = rig.App.CreateClient();

        var response = await client.PostAsJsonAsync("/api/agents/cron/suggest", new { text = "Every morning" });
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(NoAiProviderException.NotSetUpMessage, body.GetProperty("error").GetString());
    }

    // An answer that is not JSON cannot be read at all, so it is a failure of the AI and not a problem with the time.
    [Fact]
    public async Task Suggest_NotJson_Is502WithTheReason()
    {
        await using var rig = new AgentRig();
        rig.Replies(FakeLlm.Completions("Every morning at seven."));
        using var client = rig.App.CreateClient();

        var response = await client.PostAsJsonAsync("/api/agents/cron/suggest", new { text = "Every morning" });
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.StartsWith("The AI's answer could not be used: ", body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Suggest_EmptyText_Is400()
    {
        await using var rig = new AgentRig();
        using var client = rig.App.CreateClient();

        var response = await client.PostAsJsonAsync("/api/agents/cron/suggest", new { text = "   " });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(rig.App.LlmHandler.Calls);
    }

    static async Task<JsonElement> Preview(HttpClient client, string expression)
    {
        var response = await client.GetAsync($"/api/agents/cron/preview?expression={Uri.EscapeDataString(expression)}");
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    static async Task<JsonElement> Suggest(HttpClient client, string text)
    {
        var response = await client.PostAsJsonAsync("/api/agents/cron/suggest", new { text });
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }
}
