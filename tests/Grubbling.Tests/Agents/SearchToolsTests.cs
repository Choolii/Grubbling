using System.Reflection;
using System.Text.Json;
using ModelContextProtocol.Server;
using Grubbling.Agents;
using Grubbling.HomeModel;
using Grubbling.Mcp;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

// The chat with Grubbling looks up the MCP tools that read, and uses them. No other agent may, and no tool that changes
// something can be reached this way, except the ones that ask the user first.
public sealed class SearchToolsTests
{
    [Theory]
    [InlineData("manual overrides", "get_overrides")]
    [InlineData("AI cost and savings", "get_economy")]
    [InlineData("automation behind a rule", "get_instruction_automation")]
    [InlineData("rule runs", "get_rule_runs")]
    [InlineData("goal checks", "get_checks")]
    [InlineData("what needs attention", "get_attention")]
    public void Search_FindsTheToolForTheQuestion(string query, string expected)
    {
        var found = ToolSearch.Find(query, McpChatTools.All.Select(tool => (tool.Name, tool.Description)));

        Assert.Contains(expected, found);
        Assert.True(found.Count <= ToolSearch.MaxFound);
    }

    [Fact]
    public void Search_IgnoresWordsThatPointToNoTool()
    {
        Assert.Empty(ToolSearch.Find("what and the", McpChatTools.All.Select(tool => (tool.Name, tool.Description))));
    }

    [Fact]
    public async Task AToolThatWasFound_CanBeCalled_InTheSameRun()
    {
        await using var rig = new AgentRig();
        await rig.Get<HomeStore>().AddNoteAsync("The hall light is for guests", null);
        rig.Replies(
            FakeLlm.ToolReply(null, 1, 1, ("call_1", "search_tools", """{"query":"home notes"}""")),
            FakeLlm.ToolReply(null, 1, 1, ("call_2", "get_home_notes", "{}")),
            FakeLlm.ToolReply("The hall light is for guests.", 1, 1));

        var run = await rig.Get<AgentChatRuns>().RunAsync(MainAgent.Id, CancellationToken.None);

        Assert.Equal(AgentRunStatus.Done, run!.Status);
        Assert.Contains("The hall light is for guests", run.Steps[1].Answer);
        Assert.DoesNotContain("get_home_notes", ToolNames(rig.App.LlmHandler.Bodies[0]));
        Assert.Contains("get_home_notes", ToolNames(rig.App.LlmHandler.Bodies[1]));
    }

    [Fact]
    public async Task TheNextMessage_HasTheToolsThatWereUsedBefore()
    {
        await using var rig = new AgentRig();
        rig.Replies(
            FakeLlm.ToolReply(null, 1, 1, ("call_1", "get_overrides", "{}")),
            FakeLlm.ToolReply("None.", 1, 1));
        var chats = rig.Get<AgentChatRuns>();
        await chats.RunAsync(MainAgent.Id, CancellationToken.None);

        await chats.RunAsync(MainAgent.Id, CancellationToken.None);

        Assert.Contains("get_overrides", ToolNames(rig.App.LlmHandler.Body));
    }

    [Fact]
    public async Task ASearchThatFindsNothing_ListsTheNames()
    {
        await using var rig = new AgentRig();
        var context = rig.Context(MainAgent.Build());

        var answer = await rig.Tool("search_tools").RunAsync(AgentSchema.Parse("""{"query":"zzzz"}"""), context, CancellationToken.None);

        Assert.Contains("get_overrides", answer);
        Assert.Empty(context.LoadedTools);
    }

    [Fact]
    public async Task AnotherAgent_CannotSearch_OrCallAnMcpTool()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent("search_tools", "get_overrides");
        var toolbox = rig.Get<AgentToolbox>();

        Assert.Null(toolbox.FindFor(agent, "search_tools"));
        Assert.Null(toolbox.FindFor(agent, "get_overrides"));
        Assert.DoesNotContain(toolbox.SpecsFor(agent, new HashSet<string> { "get_overrides" }), spec => spec.Name == "get_overrides");
    }

    // The guard of the chat: whatever tool is added to MCP later, one that is not marked read-only stays out, unless it is
    // one of the changes the chat may ask for. Those only ask.
    [Fact]
    public async Task AToolThatChangesSomething_IsNotInTheChat_OrOnlyAsks()
    {
        await using var rig = new AgentRig();
        var toolbox = rig.Get<AgentToolbox>();
        var changing = typeof(McpChatTools).Assembly.GetTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Select(method => method.GetCustomAttribute<McpServerToolAttribute>())
            .Where(tool => tool is { ReadOnly: false })
            .Select(tool => tool!.Name!)
            .ToList();

        Assert.NotEmpty(changing);
        var inChat = changing.Where(name => toolbox.FindFor(MainAgent.Build(), name) is not null).ToList();
        Assert.Equal(ChatChanges.Names.Order(), inChat.Order());
        Assert.All(inChat, name => Assert.IsType<ChatChangeTool>(toolbox.FindFor(MainAgent.Build(), name)));
        Assert.Null(toolbox.FindFor(MainAgent.Build(), "get_agent_messages"));
        Assert.All(McpChatTools.All, tool => Assert.DoesNotContain(tool.Method.GetParameters(), item => item.ParameterType == typeof(McpChanges)));
    }

    // The model is told only of the arguments it fills in, never of the app's own services.
    [Fact]
    public async Task EveryTool_HasASchemaWithoutTheServices()
    {
        await using var rig = new AgentRig();
        var tools = rig.Get<McpChatTools>();

        Assert.All(McpChatTools.All, tool =>
        {
            var schema = tools.Find(tool.Name)!.Parameters;
            Assert.Equal("object", schema.GetProperty("type").GetString());
            if (schema.TryGetProperty("properties", out var properties))
            {
                Assert.All(properties.EnumerateObject(), property => Assert.True(property.Value.TryGetProperty("description", out _), $"{tool.Name}.{property.Name}"));
            }
        });
    }

    // A tool that takes its services directly, and answers with a record and not with the page's text.
    [Fact]
    public async Task AToolThatAnswersWithARecord_GivesJson()
    {
        await using var rig = new AgentRig();
        var context = rig.Context(MainAgent.Build());

        var answer = await rig.Get<McpChatTools>().Find("list_instructions")!
            .RunAsync(AgentSchema.Parse("""{"status":"active"}"""), context, CancellationToken.None);

        using var json = JsonDocument.Parse(answer);
        Assert.Equal("missing_data", json.RootElement.GetProperty("status").GetString());
    }

    // Runs each tool that needs no arguments, the way the chat does. A wrong path or a service that is missing shows here.
    [Fact]
    public async Task EveryToolWithoutRequiredArguments_Answers()
    {
        await using var rig = new AgentRig();
        var context = rig.Context(MainAgent.Build());
        var tools = rig.Get<McpChatTools>();
        var ran = 0;

        foreach (var name in McpChatTools.All.Select(tool => tool.Name))
        {
            var tool = tools.Find(name)!;
            if (tool.Parameters.TryGetProperty("required", out var required) && required.GetArrayLength() > 0)
            {
                continue;
            }

            var answer = await tool.RunAsync(AgentSchema.Parse("{}"), context, CancellationToken.None);

            Assert.NotEmpty(answer);
            Assert.False(answer.Contains("\"mcpError\":404") || answer.Contains("\"mcpError\":500"), $"{name}: {answer}");
            ran++;
        }

        Assert.True(ran > 15);
    }

    static List<string?> ToolNames(string body)
    {
        using var request = JsonDocument.Parse(body);
        return request.RootElement.GetProperty("tools").EnumerateArray()
            .Select(tool => tool.GetProperty("function").GetProperty("name").GetString())
            .ToList();
    }
}
