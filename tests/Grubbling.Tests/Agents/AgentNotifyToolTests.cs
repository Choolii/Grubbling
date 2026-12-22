using System.Text.Json;
using Grubbling.Agents;
using Grubbling.Executor;
using Grubbling.Tests.Fakes;
using Grubbling.Timeline;
using Xunit;

namespace Grubbling.Tests.Agents;

// The notify tool: who it sends to, what it leaves alone, the daily cap, and what it writes to the log and the timeline.
public sealed class AgentNotifyToolTests
{
    const string Sauna = "{\"title\":\"Sauna\",\"message\":\"The sauna is warm.\"}";

    // The notify service of the pixel, as the call to Home Assistant names it.
    const string PixelCall = "POST /api/services/notify/mobile_app_pixel";

    const string KitchenCall = "POST /api/services/notify/kitchen_tablet";

    [Fact]
    public async Task SendsTheTitleAndMessage_ToEachTarget()
    {
        await using var rig = new AgentRig(changeSettings: settings => settings.DryRun = false);
        var agent = Notifying("notify.mobile_app_pixel", "notify.kitchen_tablet");

        var answer = await RunJson(rig, Sauna, agent);

        Assert.Equal(["notify.mobile_app_pixel", "notify.kitchen_tablet"], SentTo(answer));
        var index = rig.App.HomeHandler.Calls.IndexOf(PixelCall);
        var body = JsonDocument.Parse(rig.App.HomeHandler.Bodies[index]).RootElement;
        Assert.Equal("Sauna", body.GetProperty("title").GetString());
        Assert.Equal("The sauna is warm.", body.GetProperty("message").GetString());
        Assert.Contains(KitchenCall, rig.App.HomeHandler.Calls);
    }

    [Fact]
    public async Task ATestRun_SendsNothing()
    {
        await using var rig = new AgentRig(changeSettings: settings => settings.DryRun = false);

        var answer = await RunJson(rig, Sauna, Notifying("notify.mobile_app_pixel"), testRun: true);

        Assert.True(answer.GetProperty("testRun").GetBoolean());
        Assert.DoesNotContain(rig.App.HomeHandler.Calls, call => call.Contains("/api/services/"));
    }

    // Dry run is on by default in the settings, so nothing is sent. The log says what would have gone out.
    [Fact]
    public async Task DryRun_SendsNothing_AndLogsWouldNotify()
    {
        await using var rig = new AgentRig();

        var answer = await RunJson(rig, Sauna, Notifying("notify.mobile_app_pixel"));

        Assert.True(answer.GetProperty("dryRun").GetBoolean());
        Assert.DoesNotContain(rig.App.HomeHandler.Calls, call => call.Contains("/api/services/"));
        var entry = Assert.Single(await rig.Get<ActionLog>().ListAsync(100), item => item.Kind == LogKinds.DryRun);
        Assert.Equal("Would notify notify.mobile_app_pixel: Sauna", entry.Message);
    }

    [Fact]
    public async Task TheDailyCap_RefusesTheSixth()
    {
        await using var rig = new AgentRig(changeSettings: settings => settings.DryRun = false);
        var agent = Notifying("notify.mobile_app_pixel");

        for (var sent = 0; sent < NotifyTool.DailyLimit; sent++)
        {
            Assert.True((await RunJson(rig, Sauna, agent)).TryGetProperty("sentTo", out _));
        }

        var refused = await RunJson(rig, Sauna, agent);

        Assert.Equal("The agent has sent 5 notifications today. Write a note instead.", refused.GetProperty("error").GetString());
        Assert.Equal(5, rig.App.HomeHandler.Calls.Count(call => call == PixelCall));
    }

    [Fact]
    public async Task TheCap_StartsAgainTheNextDay()
    {
        await using var rig = new AgentRig(changeSettings: settings => settings.DryRun = false);
        var agent = Notifying("notify.mobile_app_pixel");
        for (var sent = 0; sent < NotifyTool.DailyLimit; sent++)
        {
            await RunJson(rig, Sauna, agent);
        }

        rig.Time.Now = rig.Time.Now.AddDays(1);
        var answer = await RunJson(rig, Sauna, agent);

        Assert.Equal(["notify.mobile_app_pixel"], SentTo(answer));
    }

    // A dry run is not sent, so it does not use up the day's notifications.
    [Fact]
    public async Task ADryRun_IsNotCountedAgainstTheCap()
    {
        await using var rig = new AgentRig(changeSettings: settings => settings.DryRun = false);
        var agent = Notifying("notify.mobile_app_pixel");
        await RunJson(rig, Sauna, agent, testRun: true);

        var answer = await RunJson(rig, Sauna, agent);

        Assert.Equal(["notify.mobile_app_pixel"], SentTo(answer));
    }

    [Fact]
    public async Task ANonNotifyTarget_IsRefused_AndNothingIsCalled()
    {
        await using var rig = new AgentRig(changeSettings: settings => settings.DryRun = false);

        var answer = await RunJson(rig, Sauna, Notifying("switch.turn_on"));

        Assert.Equal("A target is not a notify service, so nothing was sent.", answer.GetProperty("error").GetString());
        Assert.DoesNotContain(rig.App.HomeHandler.Calls, call => call.Contains("/api/services/"));
    }

    [Fact]
    public async Task AnAgentWithNoTargets_IsRefused()
    {
        await using var rig = new AgentRig(changeSettings: settings => settings.DryRun = false);

        var answer = await RunJson(rig, Sauna, Notifying());

        Assert.Equal("The agent has no one to notify. Pick who gets the agent's notifications.", answer.GetProperty("error").GetString());
    }

    [Theory]
    [InlineData("{\"title\":\"\",\"message\":\"The sauna is warm.\"}")]
    [InlineData("{\"title\":\"Sauna\"}")]
    [InlineData("{\"title\":\"Sauna\",\"message\":\"   \"}")]
    public async Task TitleAndMessageAreNeeded(string arguments)
    {
        await using var rig = new AgentRig(changeSettings: settings => settings.DryRun = false);

        var answer = await RunJson(rig, arguments, Notifying("notify.mobile_app_pixel"));

        Assert.Equal("title and message are needed: the notification's heading and its text.", answer.GetProperty("error").GetString());
        Assert.DoesNotContain(rig.App.HomeHandler.Calls, call => call.Contains("/api/services/"));
    }

    [Fact]
    public async Task TheTitleIsAtMost60Characters()
    {
        await using var rig = new AgentRig(changeSettings: settings => settings.DryRun = false);
        var title = new string('t', 61);

        var answer = await RunJson(rig, $"{{\"title\":\"{title}\",\"message\":\"x\"}}", Notifying("notify.mobile_app_pixel"));

        Assert.Equal("title is at most 60 characters.", answer.GetProperty("error").GetString());
    }

    [Fact]
    public async Task TheMessageIsAtMost500Characters()
    {
        await using var rig = new AgentRig(changeSettings: settings => settings.DryRun = false);
        var message = new string('m', 501);

        var answer = await RunJson(rig, $"{{\"title\":\"x\",\"message\":\"{message}\"}}", Notifying("notify.mobile_app_pixel"));

        Assert.Equal("message is at most 500 characters.", answer.GetProperty("error").GetString());
    }

    // Each sent notification is one log entry, under the agent's name, with its title, message and targets. The timeline
    // shows it as an information line that names the agent and the title, with the message as the reason.
    [Fact]
    public async Task ASentNotification_IsLoggedAndShownOnTheTimeline()
    {
        await using var rig = new AgentRig(changeSettings: settings => settings.DryRun = false);
        await RunJson(rig, Sauna, Notifying("notify.mobile_app_pixel", "notify.kitchen_tablet"));

        var entry = Assert.Single(await rig.Get<ActionLog>().ListAsync(100), item => item.Kind == LogKinds.AgentNotify);
        Assert.Equal("Sauna watch", entry.AgentName);
        Assert.Equal("Sauna", entry.Title);
        Assert.Equal("The sauna is warm.", entry.Message);
        Assert.Equal("notify.mobile_app_pixel, notify.kitchen_tablet", Assert.Single(entry.Details!, detail => detail.Label == "Sent to").Value);

        var item = Assert.Single(TimelineLogEvents.From([entry], AgentRig.Zone, new Dictionary<string, string?>()));
        Assert.Equal(TimelineTypes.Info, item.Type);
        Assert.Equal("Sauna watch sent a notification: Sauna", item.Title);
        Assert.Equal("The sauna is warm.", item.Why);
    }

    // A target that fails does not keep the others from hearing. The answer says who got it and who did not, and only the
    // ones that got it are logged.
    [Fact]
    public async Task WhenOneTargetFails_TheOthersAreStillSent_AndTheAnswerSaysWho()
    {
        await using var rig = new AgentRig(changeSettings: settings => settings.DryRun = false);
        rig.FailCall("/api/services/notify/mobile_app_pixel");

        var answer = await RunJson(rig, Sauna, Notifying("notify.mobile_app_pixel", "notify.kitchen_tablet"));

        Assert.Equal(["notify.kitchen_tablet"], SentTo(answer));
        Assert.Equal(["notify.mobile_app_pixel"], answer.GetProperty("failed").EnumerateArray().Select(item => item.GetString()));
        Assert.Contains("notify.mobile_app_pixel", answer.GetProperty("error").GetString());
        var entry = Assert.Single(await rig.Get<ActionLog>().ListAsync(100), item => item.Kind == LogKinds.AgentNotify);
        Assert.Equal("notify.kitchen_tablet", Assert.Single(entry.Details!).Value);
    }

    // The cap follows the agent's id, so a new name does not start the day again.
    [Fact]
    public async Task TheCap_SurvivesARename()
    {
        await using var rig = new AgentRig(changeSettings: settings => settings.DryRun = false);
        var agent = Notifying("notify.mobile_app_pixel");
        for (var sent = 0; sent < NotifyTool.DailyLimit; sent++)
        {
            await RunJson(rig, Sauna, agent);
        }

        agent.Name = "Bastu";
        var refused = await RunJson(rig, Sauna, agent);

        Assert.True(refused.TryGetProperty("error", out _));
    }

    // Nothing was sent in a dry run, and nothing else shows it, so the timeline shows the line as a muted information line.
    [Fact]
    public async Task ADryRun_ShowsOnTheTimelineAsWouldNotify()
    {
        await using var rig = new AgentRig();
        await RunJson(rig, Sauna, Notifying("notify.mobile_app_pixel"));

        var entry = Assert.Single(await rig.Get<ActionLog>().ListAsync(100), item => item.Kind == LogKinds.DryRun);
        var item = Assert.Single(TimelineLogEvents.From([entry], AgentRig.Zone, new Dictionary<string, string?>()));

        Assert.Equal(TimelineTypes.Info, item.Type);
        Assert.Equal(TimelineTints.Neutral, item.Tint);
        Assert.Equal("Sauna watch would notify: Sauna", item.Title);
    }

    static Agent Notifying(params string[] targets)
    {
        var agent = AgentRig.WholeHomeAgent("notify");
        agent.NotifyTargets = targets.ToList();
        return agent;
    }

    static List<string?> SentTo(JsonElement answer)
    {
        return answer.GetProperty("sentTo").EnumerateArray().Select(item => item.GetString()).ToList();
    }

    static async Task<JsonElement> RunJson(AgentRig rig, string argumentsJson, Agent agent, bool testRun = false)
    {
        using var arguments = JsonDocument.Parse(argumentsJson);
        var answer = await rig.Tool("notify").RunAsync(arguments.RootElement.Clone(), rig.Context(agent, testRun), CancellationToken.None);

        using var document = JsonDocument.Parse(answer);
        return document.RootElement.Clone();
    }
}
