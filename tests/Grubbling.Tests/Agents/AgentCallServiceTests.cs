using System.Text.Json;
using Grubbling.Agents;
using Grubbling.Executor;
using Grubbling.HomeModel;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Grubbling.Timeline;
using Xunit;

namespace Grubbling.Tests.Agents;

// The call_service tool through the app with a fake home: the checks in order, the decision between acting and asking, the caps,
// a test run, a dry run and a manual change. Each test that makes a call turns dry run off, as the settings say a user does.
public sealed class AgentCallServiceTests
{
    const string Reason = "Warm before the sauna";

    const string SetTemperature = "POST /api/services/climate/set_temperature";

    const string PixelCall = "POST /api/services/notify/mobile_app_pixel";

    [Fact]
    public async Task DirectlyOnAnAllowedDevice_CallsTheService_AndLogsTheAgent()
    {
        await using var rig = LiveRig();
        var agent = Acting(AgentActModes.ActDirectly);
        await AllowAsync(rig, agent, "climate.sauna");

        var answer = await CallAsync(rig, agent, Heat(21));

        Assert.Equal("ran", answer.GetProperty("outcome").GetString());
        Assert.Equal("Sauna watch: Warm before the sauna", answer.GetProperty("why").GetString());
        Assert.Contains(SetTemperature, rig.App.HomeHandler.Calls);

        var index = rig.App.HomeHandler.Calls.IndexOf(SetTemperature);
        var body = JsonDocument.Parse(rig.App.HomeHandler.Bodies[index]).RootElement;
        Assert.Equal(21, body.GetProperty("temperature").GetInt32());
        Assert.Equal("climate.sauna", body.GetProperty("entity_id").GetString());

        var entry = Assert.Single(await rig.Get<ActionLog>().ListAsync(100), item => item.Kind == LogKinds.Ran);
        Assert.Equal(agent.Id, entry.AgentId);
        Assert.Equal("Sauna watch", entry.AgentName);
        Assert.Null(entry.InstructionId);

        var item = Assert.Single(TimelineLogEvents.From([entry], AgentRig.Zone, new Dictionary<string, string?>()));
        Assert.Equal("Sauna watch: Warm before the sauna", item.Why);
    }

    // Act directly, but the user did not allow this device: the request waits, nothing is called, and the notification goes out with the link.
    [Fact]
    public async Task ActDirectly_OnADeviceWithoutTheRight_AsksFirst_AndNotifiesWithTheLink()
    {
        await using var rig = LiveRig();
        var agent = Acting(AgentActModes.ActDirectly, "notify.mobile_app_pixel");
        await rig.SaveAgentAsync(agent);

        var answer = await CallAsync(rig, agent, Heat(21));

        Assert.True(answer.GetProperty("askedTheUser").GetBoolean());
        Assert.DoesNotContain(rig.App.HomeHandler.Calls, call => call.StartsWith("POST /api/services/climate", StringComparison.Ordinal));

        var index = rig.App.HomeHandler.Calls.IndexOf(PixelCall);
        var body = JsonDocument.Parse(rig.App.HomeHandler.Bodies[index]).RootElement;
        Assert.Equal("Sauna watch asks to act", body.GetProperty("title").GetString());
        Assert.Equal("Sauna: set temperature to 21 °C. Warm before the sauna Open Grubbling to approve.", body.GetProperty("message").GetString());
        Assert.Equal("/local_grubbling", body.GetProperty("data").GetProperty("url").GetString());
        Assert.Equal("/local_grubbling", body.GetProperty("data").GetProperty("clickAction").GetString());

        var entry = Assert.Single(await rig.Get<ActionLog>().ListAsync(100), item => item.Kind == LogKinds.AgentNotify);
        Assert.Equal(answer.GetProperty("requestId").GetString(), entry.RequestId);
    }

    [Fact]
    public async Task AskFirstMode_OnADeviceWithTheRight_AsksFirst()
    {
        await using var rig = LiveRig();
        var agent = Acting(AgentActModes.AskFirst);
        await AllowAsync(rig, agent, "climate.sauna");

        var answer = await CallAsync(rig, agent, Heat(21));

        Assert.True(answer.GetProperty("askedTheUser").GetBoolean());
        Assert.DoesNotContain(rig.App.HomeHandler.Calls, call => call.StartsWith("POST /api/services/climate", StringComparison.Ordinal));
        var waiting = Assert.Single(await rig.Get<AgentActionStore>().ListPendingAsync());
        Assert.Equal("climate.sauna", waiting.EntityId);
        Assert.Equal("climate.set_temperature", waiting.Service);
    }

    [Fact]
    public async Task AProtectedDevice_IsRefused_AndNothingIsCalled()
    {
        await using var rig = LiveRig();
        var agent = Acting(AgentActModes.ActDirectly);
        await rig.SaveAgentAsync(agent);
        await rig.Get<HomeStore>().SaveProfileAsync(new DeviceProfile { EntityId = "climate.sauna", AgentsMayAct = false, IsProtected = true });

        var answer = await CallAsync(rig, agent, Heat(21));

        Assert.Equal("Sauna is protected, so the agent does not touch it.", answer.GetProperty("error").GetString());
        Assert.DoesNotContain(rig.App.HomeHandler.Calls, call => call.StartsWith("POST /api/services/climate", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AServiceNotInTheRights_IsRefused()
    {
        await using var rig = LiveRig();
        var agent = Acting(AgentActModes.ActDirectly);
        await AllowAsync(rig, agent, "climate.sauna");

        var answer = await CallAsync(rig, agent, "{\"entityId\":\"climate.sauna\",\"service\":\"climate.turn_on\",\"reason\":\"On\"}");

        Assert.Equal("The agent may not call climate.turn_on on climate.sauna. Only the devices and services in its rights are allowed.", answer.GetProperty("error").GetString());
    }

    [Fact]
    public async Task DataOutsideTheTable_IsRefused_BeforeAnythingElse()
    {
        await using var rig = LiveRig();
        var agent = Acting(AgentActModes.ActDirectly);
        await AllowAsync(rig, agent, "climate.sauna");

        var answer = await CallAsync(rig, agent, Heat(99));

        Assert.Equal("temperature must be a number from 5 to 30.", answer.GetProperty("error").GetString());
        Assert.DoesNotContain(rig.App.HomeHandler.Calls, call => call.Contains("/api/services/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ADeviceHomeAssistantDoesNotKnow_IsRefused()
    {
        await using var rig = LiveRig();
        var agent = Acting(AgentActModes.ActDirectly);
        agent.Actions = [new AgentActionRight { EntityId = "climate.ghost", Services = ["set_temperature"] }];
        await rig.SaveAgentAsync(agent);

        var answer = await CallAsync(rig, agent, "{\"entityId\":\"climate.ghost\",\"service\":\"climate.set_temperature\",\"data\":{\"temperature\":21},\"reason\":\"x\"}");

        Assert.Equal("climate.ghost is not a device Grubbling knows.", answer.GetProperty("error").GetString());
    }

    [Fact]
    public async Task AReasonIsNeeded()
    {
        await using var rig = LiveRig();
        var agent = Acting(AgentActModes.ActDirectly);
        await AllowAsync(rig, agent, "climate.sauna");

        var answer = await CallAsync(rig, agent, "{\"entityId\":\"climate.sauna\",\"service\":\"climate.set_temperature\",\"reason\":\"  \"}");

        Assert.Equal("reason is needed: one sentence on why you act.", answer.GetProperty("error").GetString());
    }

    // The run may make three actions. The fourth is refused, and the run goes on to its summary.
    [Fact]
    public async Task ARun_MayMakeThreeActions_AndNoMore()
    {
        await using var rig = LiveRig();
        var agent = Acting(AgentActModes.ActDirectly);
        await AllowAsync(rig, agent, "climate.sauna");
        var context = rig.Context(agent);

        for (var made = 0; made < AgentActLimits.MaxPerRun; made++)
        {
            Assert.Equal("ran", (await RunInContextAsync(rig, context, Heat(21))).GetProperty("outcome").GetString());
        }

        var refused = await RunInContextAsync(rig, context, Heat(21));

        Assert.Equal("This run has used its 3 actions. Write your summary now.", refused.GetProperty("error").GetString());
        Assert.Equal(AgentActLimits.MaxPerRun, rig.App.HomeHandler.Calls.Count(call => call == SetTemperature));
    }

    // Ten actions in one local day are the most. The eleventh is refused, and the count comes from the log.
    [Fact]
    public async Task AnAgent_MayMakeTenActionsADay_AndNoMore()
    {
        await using var rig = LiveRig();
        var agent = Acting(AgentActModes.ActDirectly);
        await AllowAsync(rig, agent, "climate.sauna");

        for (var made = 0; made < AgentActLimits.MaxPerDay; made++)
        {
            Assert.Equal("ran", (await CallAsync(rig, agent, Heat(21))).GetProperty("outcome").GetString());
        }

        var refused = await CallAsync(rig, agent, Heat(21));

        Assert.Equal("The agent has made 10 actions today. Write a note instead.", refused.GetProperty("error").GetString());
    }

    // A test run calls nothing and asks nothing. It says what the agent would have done.
    [Fact]
    public async Task ATestRun_CallsNothing_AsksNothing_AndSaysWhatItWouldDo()
    {
        await using var rig = LiveRig();
        var direct = Acting(AgentActModes.ActDirectly);
        await AllowAsync(rig, direct, "climate.sauna");

        var answer = await CallAsync(rig, direct, Heat(21), testRun: true);

        Assert.True(answer.GetProperty("testRun").GetBoolean());
        Assert.Equal("directly", answer.GetProperty("wouldDo").GetString());
        Assert.DoesNotContain(rig.App.HomeHandler.Calls, call => call.Contains("/api/services/", StringComparison.Ordinal));
        Assert.Empty(await rig.Get<AgentActionStore>().ListPendingAsync());

        var asking = Acting(AgentActModes.AskFirst);
        await rig.SaveAgentAsync(asking);
        var asked = await CallAsync(rig, asking, Heat(21), testRun: true);

        Assert.Equal("ask first", asked.GetProperty("wouldDo").GetString());
        Assert.Empty(await rig.Get<AgentActionStore>().ListPendingAsync());
    }

    // Dry run is on in the settings the rig starts with. The call is written down as it would be, and nothing is sent.
    [Fact]
    public async Task DryRun_IsServiceRunnersWould_AndCallsNothing()
    {
        await using var rig = new AgentRig();
        rig.SetEntity("climate.sauna", "heat", null, ("friendly_name", "Sauna"), ("temperature", 20));
        var agent = Acting(AgentActModes.ActDirectly);
        await AllowAsync(rig, agent, "climate.sauna");

        var answer = await CallAsync(rig, agent, Heat(21));

        Assert.Equal("dry_run", answer.GetProperty("outcome").GetString());
        Assert.DoesNotContain(rig.App.HomeHandler.Calls, call => call.Contains("/api/services/", StringComparison.Ordinal));
        var entry = Assert.Single(await rig.Get<ActionLog>().ListAsync(100), item => item.Kind == LogKinds.DryRun);
        Assert.StartsWith("Would call climate.set_temperature on climate.sauna: Sauna watch: ", entry.Message);
    }

    // The rights are read again at the call, so a right the user took away after the run began is not used.
    [Fact]
    public async Task ARightTakenAwayDuringTheRun_IsNotUsed()
    {
        await using var rig = LiveRig();
        var agent = Acting(AgentActModes.ActDirectly);
        await AllowAsync(rig, agent, "climate.sauna");
        var context = rig.Context(agent, false);

        var saved = await rig.Get<AgentStore>().GetAsync(agent.Id);
        saved!.Actions = [];
        await rig.Get<AgentStore>().SaveAsync(saved);

        var answer = await RunInContextAsync(rig, context, Heat(21));

        Assert.Contains("may not call", answer.GetProperty("error").GetString());
        Assert.DoesNotContain(rig.App.HomeHandler.Calls, call => call == SetTemperature);
    }

    // A change made by hand wins, as it does for an instruction. The answer says so, with ServiceRunner's reason.
    [Fact]
    public async Task AManualChange_IsSkipped_WithServiceRunnersReason()
    {
        await using var rig = LiveRig();
        var agent = Acting(AgentActModes.ActDirectly);
        await AllowAsync(rig, agent, "climate.sauna");
        await rig.Get<OverrideTracker>().StartOverrideAsync("climate.sauna", rig.Time.Now.AddHours(3));

        var answer = await CallAsync(rig, agent, Heat(21));

        Assert.Equal("skipped", answer.GetProperty("outcome").GetString());
        Assert.Contains("you changed climate.sauna by hand", answer.GetProperty("why").GetString());
        Assert.DoesNotContain(rig.App.HomeHandler.Calls, call => call == SetTemperature);
    }

    // A rig where dry run is off, so a call really goes to Home Assistant. The sauna is a heater that reports its target.
    static AgentRig LiveRig()
    {
        var rig = new AgentRig(changeSettings: settings => settings.DryRun = false);
        rig.SetEntity("climate.sauna", "heat", null, ("friendly_name", "Sauna"), ("temperature", 20));
        return rig;
    }

    // An agent that may act on the sauna with the set_temperature and turn_off services, in the given mode.
    static Agent Acting(string mode, params string[] notifyTargets)
    {
        var agent = AgentRig.WholeHomeAgent("call_service", "notify");
        agent.ActMode = mode;
        agent.Actions = [new AgentActionRight { EntityId = "climate.sauna", Services = ["set_temperature", "turn_off"] }];
        agent.NotifyTargets = notifyTargets.ToList();
        return agent;
    }

    // Marks the device as one the user let agents act on, and saves the agent. ServiceRunner reads the agent from the store,
    // so a call made for an agent that is not saved is refused, as it would be in the app.
    static async Task AllowAsync(AgentRig rig, Agent agent, string entityId)
    {
        await rig.SaveAgentAsync(agent);
        await rig.Get<HomeStore>().SaveProfileAsync(new DeviceProfile { EntityId = entityId, AgentsMayAct = true });
    }

    static string Heat(int temperature)
    {
        return $"{{\"entityId\":\"climate.sauna\",\"service\":\"climate.set_temperature\",\"data\":{{\"temperature\":{temperature}}},\"reason\":\"{Reason}\"}}";
    }

    static Task<JsonElement> CallAsync(AgentRig rig, Agent agent, string argumentsJson, bool testRun = false)
    {
        return RunInContextAsync(rig, rig.Context(agent, testRun), argumentsJson);
    }

    static async Task<JsonElement> RunInContextAsync(AgentRig rig, AgentToolContext context, string argumentsJson)
    {
        using var arguments = JsonDocument.Parse(argumentsJson);
        var answer = await rig.Tool("call_service").RunAsync(arguments.RootElement.Clone(), context, CancellationToken.None);

        using var document = JsonDocument.Parse(answer);
        return document.RootElement.Clone();
    }
}
