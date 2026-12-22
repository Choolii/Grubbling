using System.Net;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Grubbling.Executor;
using Grubbling.HomeModel;
using Grubbling.Llm;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Mcp;

// The Instructions page as tools. Each one calls the page's API, so it answers as the page does, and a change needs the
// client's right and is written on the timeline.
public sealed class McpInstructionToolsTests
{
    [Fact]
    public async Task GetLog_AnswersAsThePageDoes()
    {
        await using var rig = new PlannerRig();
        await rig.Get<ActionLog>().AddAsync(new LogEntry
        {
            TimeUtc = PlannerRig.NowUtc,
            Kind = LogKinds.McpChange,
            AgentName = "Test assistant",
            Message = "Paused instruction abc12345"
        }, CancellationToken.None);
        await using var server = await McpTestServer.StartAsync(rig, enabled: true);
        await using var client = await server.ConnectAsync();

        var answer = await TextAsync(client, "get_log", new() { ["limit"] = 10 });
        var page = await rig.App.CreateClient().GetStringAsync("/api/log?limit=10");

        Assert.Equal(page, answer);
        Assert.Contains("Paused instruction abc12345", answer);
    }

    [Fact]
    public async Task PauseInstruction_PausesAnActiveInstruction_AndWritesItOnTheTimeline()
    {
        await using var rig = new PlannerRig();
        var instruction = await rig.SaveGoalAsync();
        await using var server = await McpTestServer.StartAsync(rig, enabled: true, canChange: true);
        await using var client = await server.ConnectAsync();

        var answer = await TextAsync(client, "pause_instruction", new() { ["id"] = instruction.Id });

        Assert.DoesNotContain("mcpError", answer);
        var saved = await rig.Get<InstructionStore>().GetAsync(instruction.Id);
        Assert.Equal(InstructionStatus.Paused, saved!.Status);
        Assert.Contains(
            await rig.Get<ActionLog>().ListAsync(50),
            item => item.Kind == LogKinds.McpChange && item.Message == $"Paused instruction {instruction.Id}");
    }

    [Fact]
    public async Task ActivateInstruction_SwitchesOnAReadyInstruction()
    {
        await using var rig = new PlannerRig();
        // The home lists its devices from Home Assistant's states, and the heater must be one of them. It is also shiftable.
        // The rig's clock is late morning, so the water is ready later than 06:30.
        rig.Routes["/api/states"] = new FakeRoute(HttpStatusCode.OK, """[{"entity_id":"switch.water_heater","state":"off","attributes":{"friendly_name":"Water heater"}}]""");
        await rig.Get<HomeStore>().SaveProfileAsync(new DeviceProfile { EntityId = PlannerRig.Heater, CanShift = true, PowerKw = 2 });
        var instruction = await rig.SaveGoalAsync(status: InstructionStatus.Ready, readyBy: ["23:00"]);
        await using var server = await McpTestServer.StartAsync(rig, enabled: true, canChange: true);
        await using var client = await server.ConnectAsync();

        var answer = await TextAsync(client, "activate_instruction", new() { ["id"] = instruction.Id });

        Assert.DoesNotContain("mcpError", answer);
        var saved = await rig.Get<InstructionStore>().GetAsync(instruction.Id);
        Assert.Equal(InstructionStatus.Active, saved!.Status);
    }

    [Fact]
    public async Task AnswerInstruction_SendsTheAnswer_AndWritesItOnTheTimeline()
    {
        await using var rig = new PlannerRig();
        await rig.Get<ProviderStore>().AddProviderWithModelAsync("Draft", "http://llm.test/v1", "test-model");
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(DraftReplies.WaterHeaterGoal));
        await SaveQuestionAsync(rig, "abc12345");
        await using var server = await McpTestServer.StartAsync(rig, enabled: true, canChange: true);
        await using var client = await server.ConnectAsync();

        var answer = await TextAsync(client, "answer_instruction", new() { ["id"] = "abc12345", ["answer"] = "The water heater" });

        Assert.DoesNotContain("mcpError", answer);
        var saved = await rig.Get<InstructionStore>().GetAsync("abc12345");
        Assert.Contains(saved!.Conversation, message => message.Content == "The water heater");
        Assert.Contains(
            await rig.Get<ActionLog>().ListAsync(50),
            item => item.Kind == LogKinds.McpChange && item.Message == "Answered instruction abc12345");
    }

    [Fact]
    public async Task PauseInstruction_IsRefused_WithoutTheRight()
    {
        await using var rig = new PlannerRig();
        var instruction = await rig.SaveGoalAsync();
        await using var server = await McpTestServer.StartAsync(rig, enabled: true);
        await using var client = await server.ConnectAsync();

        var answer = await TextAsync(client, "pause_instruction", new() { ["id"] = instruction.Id });

        Assert.Contains("may only read", answer);
        var saved = await rig.Get<InstructionStore>().GetAsync(instruction.Id);
        Assert.Equal(InstructionStatus.Active, saved!.Status);
    }

    static Task SaveQuestionAsync(PlannerRig rig, string id)
    {
        return rig.Get<InstructionStore>().SaveAsync(new Instruction
        {
            Id = id,
            Text = "Heat the water for showers",
            Status = InstructionStatus.NeedsInfo,
            Questions = ["Which water heater should I use?"]
        });
    }

    static async Task<string> TextAsync(McpClient client, string name, Dictionary<string, object?> arguments)
    {
        var result = await client.CallToolAsync(name, arguments);
        return string.Join("", result.Content.OfType<TextContentBlock>().Select(block => block.Text));
    }
}
