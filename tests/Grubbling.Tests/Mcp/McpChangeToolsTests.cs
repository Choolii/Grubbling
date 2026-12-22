using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Grubbling.Executor;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Mcp;

// The tools that mirror the page call its API, so they answer as the page does. A change needs the client's right, and is
// written on the timeline under the client's name.
public sealed class McpChangeToolsTests
{
    [Fact]
    public async Task GetInstruction_AnswersAsThePageDoes()
    {
        await using var rig = new PlannerRig();
        await SaveInstructionAsync(rig, "abc12345");
        await using var server = await McpTestServer.StartAsync(rig, enabled: true);
        await using var client = await server.ConnectAsync();

        var answer = await TextAsync(client, "get_instruction", new() { ["id"] = "abc12345" });

        Assert.Contains("\"abc12345\"", answer);
        Assert.Contains("Turn on the lamp", answer);
    }

    [Fact]
    public async Task AChange_IsRefused_WithoutTheRight()
    {
        await using var rig = new PlannerRig();
        await SaveInstructionAsync(rig, "abc12345");
        await using var server = await McpTestServer.StartAsync(rig, enabled: true);
        await using var client = await server.ConnectAsync();

        var answer = await TextAsync(client, "delete_instruction", new() { ["id"] = "abc12345" });

        Assert.Contains("may only read", answer);
        Assert.NotNull(await rig.Get<InstructionStore>().GetAsync("abc12345"));
    }

    [Fact]
    public async Task AChange_WithTheRight_IsMade_AndWrittenOnTheTimeline()
    {
        await using var rig = new PlannerRig();
        await SaveInstructionAsync(rig, "abc12345");
        await using var server = await McpTestServer.StartAsync(rig, enabled: true, canChange: true);
        await using var client = await server.ConnectAsync();

        await TextAsync(client, "delete_instruction", new() { ["id"] = "abc12345" });

        Assert.Null(await rig.Get<InstructionStore>().GetAsync("abc12345"));
        var entry = Assert.Single(await rig.Get<ActionLog>().ListAsync(50), item => item.Kind == LogKinds.McpChange);
        Assert.Equal("Test assistant", entry.AgentName);
        Assert.Equal("Deleted instruction abc12345", entry.Message);
    }

    [Fact]
    public async Task APageError_IsPassedOn_AndNothingIsWritten()
    {
        await using var rig = new PlannerRig();
        await using var server = await McpTestServer.StartAsync(rig, enabled: true, canChange: true);
        await using var client = await server.ConnectAsync();

        var answer = await TextAsync(client, "delete_instruction", new() { ["id"] = "missing1" });

        Assert.Contains("\"mcpError\":404", answer);
        Assert.DoesNotContain(await rig.Get<ActionLog>().ListAsync(50), item => item.Kind == LogKinds.McpChange);
    }

    static Task SaveInstructionAsync(PlannerRig rig, string id)
    {
        return rig.Get<InstructionStore>().SaveAsync(new Instruction
        {
            Id = id,
            Text = "Turn on the lamp at sunset",
            Summary = "Lamp at sunset",
            Status = InstructionStatus.Ready
        });
    }

    static async Task<string> TextAsync(McpClient client, string name, Dictionary<string, object?> arguments)
    {
        var result = await client.CallToolAsync(name, arguments);
        return string.Join("", result.Content.OfType<TextContentBlock>().Select(block => block.Text));
    }
}
