using System.Text.Json;
using Grubbling.Agents;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

// The two suggest tools: what is stored, what is refused, the limit of open suggestions and the same text twice.
public sealed class AgentSuggestToolsTests
{
    const string Floor = "switch.floor_heat";
    const string Water = "switch.water_heater";

    const string InstructionText = "Floor heat on at 05:30 on cold days.";

    const string Reason = "It was 19 degrees in the bedroom.";

    [Fact]
    public async Task SuggestInstruction_IsStored_WithItsAgentAndRun()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent("suggest_instruction");

        var answer = await RunJson(rig, "suggest_instruction", Arguments(InstructionText, Reason), agent);

        Assert.True(answer.GetProperty("ok").GetBoolean());
        var stored = Assert.Single(await Store(rig).ListAsync());
        Assert.Equal(answer.GetProperty("suggestionId").GetString(), stored.Id);
        Assert.Equal(agent.Id, stored.AgentId);
        Assert.Equal("Sauna watch", stored.AgentName);
        Assert.Equal("run0001", stored.RunId);
        Assert.Equal(AgentSuggestionKinds.Instruction, stored.Kind);
        Assert.Equal(InstructionText, stored.Text);
        Assert.Equal(Reason, stored.Reason);
        Assert.Equal(AgentSuggestionStatus.Open, stored.Status);
        Assert.Null(stored.InstructionId);
        Assert.False(stored.TestRun);
        Assert.Equal(rig.Time.Now, stored.CreatedUtc);
    }

    [Fact]
    public async Task SuggestInstruction_AChange_NamesAnInstructionThatExists()
    {
        await using var rig = new AgentRig();
        await rig.Get<InstructionStore>().SaveAsync(new Instruction { Id = "floor001", Text = "Floor heat on at 06:30", Status = InstructionStatus.Active });

        await RunJson(rig, "suggest_instruction", Arguments(InstructionText, Reason, "\"instructionId\":\"floor001\","), AgentRig.WholeHomeAgent("suggest_instruction"));

        var stored = Assert.Single(await Store(rig).ListAsync());
        Assert.Equal("floor001", stored.InstructionId);
    }

    [Fact]
    public async Task SuggestInstruction_AnUnknownInstruction_IsRefused()
    {
        await using var rig = new AgentRig();

        var answer = await RunJson(rig, "suggest_instruction", Arguments(InstructionText, Reason, "\"instructionId\":\"nope0001\","), AgentRig.WholeHomeAgent("suggest_instruction"));

        Assert.Equal("No instruction with id 'nope0001'.", answer.GetProperty("error").GetString());
        Assert.Empty(await Store(rig).ListAsync());
    }

    [Fact]
    public async Task SuggestInstruction_TheTextIsAtMostAsLongAsAnInstruction()
    {
        await using var rig = new AgentRig();
        var text = new string('i', 3001);

        var answer = await RunJson(rig, "suggest_instruction", Arguments(text, Reason), AgentRig.WholeHomeAgent("suggest_instruction"));

        Assert.Equal("text is at most 3000 characters.", answer.GetProperty("error").GetString());
        Assert.Empty(await Store(rig).ListAsync());
    }

    [Fact]
    public async Task SuggestInstruction_TheReasonIsAtMost200Characters()
    {
        await using var rig = new AgentRig();
        var reason = new string('r', 201);

        var answer = await RunJson(rig, "suggest_instruction", Arguments(InstructionText, reason), AgentRig.WholeHomeAgent("suggest_instruction"));

        Assert.Equal("reason is at most 200 characters.", answer.GetProperty("error").GetString());
    }

    [Fact]
    public async Task SuggestMemory_AnEntityOutsideTheScope_IsRefused()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent("suggest_memory");
        agent.Scope = new AgentScope { EntityIds = [Floor] };

        var answer = await RunJson(rig, "suggest_memory", Arguments("The water heater takes an hour.", Reason, $"\"entityId\":\"{Water}\","), agent);

        Assert.Equal($"{Water} is not in this agent's scope", answer.GetProperty("error").GetString());
        Assert.Empty(await Store(rig).ListAsync());
    }

    [Fact]
    public async Task SuggestMemory_AnEntityInTheScope_IsStoredWithIt()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent("suggest_memory");
        agent.Scope = new AgentScope { EntityIds = [Floor] };

        await RunJson(rig, "suggest_memory", Arguments("The floor takes 2 hours to warm up.", Reason, $"\"entityId\":\"{Floor}\","), agent);

        var stored = Assert.Single(await Store(rig).ListAsync());
        Assert.Equal(AgentSuggestionKinds.Memory, stored.Kind);
        Assert.Equal(Floor, stored.EntityId);
    }

    [Fact]
    public async Task SuggestMemory_ANoteAboutTheHome_HasNoEntity()
    {
        await using var rig = new AgentRig();

        await RunJson(rig, "suggest_memory", Arguments("The house is cold on the north side.", Reason), AgentRig.WholeHomeAgent("suggest_memory"));

        var stored = Assert.Single(await Store(rig).ListAsync());
        Assert.Null(stored.EntityId);
    }

    [Fact]
    public async Task SuggestMemory_TheTextIsAtMost300Characters()
    {
        await using var rig = new AgentRig();
        var text = new string('n', 301);

        var answer = await RunJson(rig, "suggest_memory", Arguments(text, Reason), AgentRig.WholeHomeAgent("suggest_memory"));

        Assert.Equal("text is at most 300 characters.", answer.GetProperty("error").GetString());
    }

    // An agent has at most three open suggestions, so it does not pile them up while the user is away.
    [Fact]
    public async Task ThreeOpen_TheFourthIsRefused()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent("suggest_memory");
        for (var index = 1; index <= AgentSuggestionStore.MaxOpenPerAgent; index++)
        {
            await RunJson(rig, "suggest_memory", Arguments($"Note {index}.", Reason), agent);
        }

        var answer = await RunJson(rig, "suggest_memory", Arguments("Note 4.", Reason), agent);

        Assert.Equal(
            "The agent already has 3 open suggestions. Wait until the user has answered them.",
            answer.GetProperty("error").GetString());
        Assert.Equal(3, (await Store(rig).ListAsync()).Count);
    }

    [Fact]
    public async Task ANewOne_IsAllowed_OnceOneIsAnswered()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent("suggest_memory");
        for (var index = 1; index <= AgentSuggestionStore.MaxOpenPerAgent; index++)
        {
            await RunJson(rig, "suggest_memory", Arguments($"Note {index}.", Reason), agent);
        }

        var first = (await Store(rig).ListAsync()).First();
        await Store(rig).SetStatusAsync(first.Id, AgentSuggestionStatus.Dismissed);
        var answer = await RunJson(rig, "suggest_memory", Arguments("Note 4.", Reason), agent);

        Assert.True(answer.GetProperty("ok").GetBoolean());
    }

    // The same text that is still open is not added again. The agent is told so, and the list keeps one.
    [Fact]
    public async Task TheSameTextTwice_IsNotAddedAgain()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent("suggest_memory");
        await RunJson(rig, "suggest_memory", Arguments("The floor takes 2 hours.", Reason), agent);

        var answer = await RunJson(rig, "suggest_memory", Arguments("The floor takes 2 hours.", Reason), agent);

        Assert.True(answer.GetProperty("alreadySuggested").GetBoolean());
        Assert.False(answer.TryGetProperty("suggestionId", out _));
        Assert.Single(await Store(rig).ListAsync());
    }

    // The limit and the same-text check are per agent, so another agent may suggest the same words.
    [Fact]
    public async Task TheSameTextForAnotherAgent_IsAdded()
    {
        await using var rig = new AgentRig();
        await RunJson(rig, "suggest_memory", Arguments("The floor takes 2 hours.", Reason), AgentRig.WholeHomeAgent("suggest_memory"));

        var other = AgentRig.WholeHomeAgent("suggest_memory");
        other.Name = "Floor watch";
        var answer = await RunJson(rig, "suggest_memory", Arguments("The floor takes 2 hours.", Reason), other);

        Assert.True(answer.GetProperty("ok").GetBoolean());
        Assert.Equal(2, (await Store(rig).ListAsync()).Count);
    }

    // A suggestion from a test run is kept, because it needs the user's answer. It carries the flag, so the page can say so.
    [Fact]
    public async Task ATestRun_KeepsTheSuggestion_WithTheFlag()
    {
        await using var rig = new AgentRig();

        await RunJson(rig, "suggest_memory", Arguments("The floor takes 2 hours.", Reason), AgentRig.WholeHomeAgent("suggest_memory"), testRun: true);

        var stored = Assert.Single(await Store(rig).ListAsync());
        Assert.True(stored.TestRun);
    }

    static AgentSuggestionStore Store(AgentRig rig)
    {
        return rig.Get<AgentSuggestionStore>();
    }

    static string Arguments(string text, string reason, string extra = "")
    {
        return $"{{{extra}\"text\":\"{text}\",\"reason\":\"{reason}\"}}";
    }

    static async Task<JsonElement> RunJson(AgentRig rig, string tool, string argumentsJson, Agent agent, bool testRun = false)
    {
        using var arguments = JsonDocument.Parse(argumentsJson);
        var answer = await rig.Tool(tool).RunAsync(arguments.RootElement.Clone(), rig.Context(agent, testRun), CancellationToken.None);

        using var document = JsonDocument.Parse(answer);
        return document.RootElement.Clone();
    }
}
