using System.Text.Json;
using Grubbling.Agents;
using Grubbling.Executor;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

// The tools that read what Grubbling recorded (the timeline and the instructions), and the one that writes a note.
public sealed class AgentRecordToolsTests
{
    const string Floor = "switch.floor_heat";
    const string Water = "switch.water_heater";

    [Fact]
    public async Task GetTimeline_ReadsTheDayAsText()
    {
        await using var rig = await HomeWithTimelineAsync();

        var text = await RunText(rig, "get_timeline", "{}", AgentRig.WholeHomeAgent("get_timeline"));

        Assert.Contains("Floor heating changed by hand", text);
        Assert.Contains("You switched it on.", text);
        Assert.Contains("The garage door was left open.", text);
    }

    [Fact]
    public async Task GetTimeline_LeavesOutTheEventsOfDevicesOutsideTheScope()
    {
        await using var rig = await HomeWithTimelineAsync();
        var agent = AgentRig.WholeHomeAgent("get_timeline");
        agent.Scope = new AgentScope { EntityIds = [Floor] };

        var text = await RunText(rig, "get_timeline", "{}", agent);

        Assert.Contains("Floor heating changed by hand", text);
        Assert.DoesNotContain("Water heater", text);
        Assert.Contains("The garage door was left open.", text);
    }

    [Fact]
    public async Task GetTimeline_GivesErrorTextForAnUnreadableDay()
    {
        await using var rig = await HomeWithTimelineAsync();

        var answer = await RunJson(rig, "get_timeline", "{\"day\":\"6 November\"}", AgentRig.WholeHomeAgent("get_timeline"));

        Assert.Equal("day must be a date such as 2026-11-09.", answer.GetProperty("error").GetString());
    }

    [Fact]
    public async Task GetInstructions_ShowsTheOnesAboutTheScope()
    {
        await using var rig = new AgentRig();
        var instructions = rig.Get<InstructionStore>();
        await instructions.SaveAsync(FloorRule());
        await instructions.SaveAsync(WaterGoal());
        var agent = AgentRig.WholeHomeAgent("get_instructions");
        agent.Scope = new AgentScope { EntityIds = [Floor] };

        var answer = await RunJson(rig, "get_instructions", "{}", agent);

        var shown = Assert.Single(answer.GetProperty("instructions").EnumerateArray());
        Assert.Equal("floor001", shown.GetProperty("id").GetString());
        Assert.Equal("rule", shown.GetProperty("kind").GetString());
        Assert.Equal("active", shown.GetProperty("status").GetString());
        Assert.Equal("Floor heat on at 06:30.", shown.GetProperty("summary").GetString());
    }

    [Fact]
    public async Task GetInstructions_WholeHomeSeesAll()
    {
        await using var rig = new AgentRig();
        var instructions = rig.Get<InstructionStore>();
        await instructions.SaveAsync(FloorRule());
        await instructions.SaveAsync(WaterGoal());

        var answer = await RunJson(rig, "get_instructions", "{}", AgentRig.WholeHomeAgent("get_instructions"));

        var kinds = answer.GetProperty("instructions").EnumerateArray().Select(item => item.GetProperty("kind").GetString()).ToList();
        Assert.Equal(["rule", "goal"], kinds);
    }

    [Fact]
    public async Task WriteNote_WritesALineUnderTheAgentsName()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent("write_note");

        var answer = await RunJson(rig, "write_note", "{\"text\":\"The sauna is warm.\"}", agent);

        Assert.True(answer.GetProperty("ok").GetBoolean());
        var entry = Assert.Single(await rig.Get<ActionLog>().ListAsync(100), item => item.Kind == LogKinds.AgentNote);
        Assert.Equal("Sauna watch", entry.AgentName);
        Assert.Equal("The sauna is warm.", entry.Message);
        Assert.Equal(rig.Time.Now, entry.TimeUtc);
    }

    [Fact]
    public async Task WriteNote_InATestRun_WritesNothing()
    {
        await using var rig = new AgentRig();

        var answer = await RunJson(rig, "write_note", "{\"text\":\"The sauna is warm.\"}", AgentRig.WholeHomeAgent("write_note"), testRun: true);

        Assert.True(answer.GetProperty("testRun").GetBoolean());
        Assert.DoesNotContain(await rig.Get<ActionLog>().ListAsync(100), item => item.Kind == LogKinds.AgentNote);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"text\":\"   \"}")]
    public async Task WriteNote_NeedsText(string arguments)
    {
        await using var rig = new AgentRig();

        var answer = await RunJson(rig, "write_note", arguments, AgentRig.WholeHomeAgent("write_note"));

        Assert.True(answer.TryGetProperty("error", out _));
        Assert.DoesNotContain(await rig.Get<ActionLog>().ListAsync(100), item => item.Kind == LogKinds.AgentNote);
    }

    [Fact]
    public async Task WriteNote_RefusesMoreThan300Characters()
    {
        await using var rig = new AgentRig();
        var text = new string('n', 301);

        var answer = await RunJson(rig, "write_note", $"{{\"text\":\"{text}\"}}", AgentRig.WholeHomeAgent("write_note"));

        Assert.Equal("text is at most 300 characters.", answer.GetProperty("error").GetString());
    }

    // A home with a floor heater the user switched on by hand, a water heater that was changed too, and a warning.
    static async Task<AgentRig> HomeWithTimelineAsync()
    {
        var rig = new AgentRig();
        rig.SetEntity(Floor, "on", null, ("friendly_name", "Floor heating"));
        rig.SetEntity(Water, "on", null, ("friendly_name", "Water heater"));
        rig.SetArea(Floor, "Bathroom");
        rig.SetArea(Water, "Utility");

        var log = rig.Get<ActionLog>();
        await log.AddAsync(new LogEntry { TimeUtc = rig.Time.Now, Kind = LogKinds.Override, EntityId = Floor, Message = "You switched it on." });
        await log.AddAsync(new LogEntry { TimeUtc = rig.Time.Now, Kind = LogKinds.Override, EntityId = Water, Message = "You switched it off." });
        await log.AddAsync(new LogEntry { TimeUtc = rig.Time.Now, Kind = LogKinds.Warning, Message = "The garage door was left open." });
        return rig;
    }

    static Instruction FloorRule()
    {
        return new Instruction
        {
            Id = "floor001",
            Text = "Floor heat on at 06:30",
            Status = InstructionStatus.Active,
            Summary = "Floor heat on at 06:30.",
            Rule = new Rule
            {
                Trigger = new RuleTrigger { Type = "time", At = "06:30" },
                Actions = [new RuleAction { Service = "switch.turn_on", EntityId = Floor }]
            }
        };
    }

    static Instruction WaterGoal()
    {
        return new Instruction
        {
            Id = "water001",
            Text = "Heat the water before 06:30",
            Status = InstructionStatus.Active,
            Summary = "Heat the water before 06:30.",
            Goal = new Goal { EntityId = Water, RunHours = 2, ReadyBy = ["06:30"] }
        };
    }

    static async Task<string> RunText(AgentRig rig, string tool, string argumentsJson, Agent agent)
    {
        using var arguments = JsonDocument.Parse(argumentsJson);
        return await rig.Tool(tool).RunAsync(arguments.RootElement.Clone(), rig.Context(agent), CancellationToken.None);
    }

    static async Task<JsonElement> RunJson(AgentRig rig, string tool, string argumentsJson, Agent agent, bool testRun = false)
    {
        using var arguments = JsonDocument.Parse(argumentsJson);
        var answer = await rig.Tool(tool).RunAsync(arguments.RootElement.Clone(), rig.Context(agent, testRun), CancellationToken.None);

        using var document = JsonDocument.Parse(answer);
        return document.RootElement.Clone();
    }
}
