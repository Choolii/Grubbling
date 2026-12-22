using System.Text.Json;
using Grubbling.Agents;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

// The remember tool: an agent adds, changes and forgets its own notes, within the limits, and a test run saves nothing.
public sealed class AgentRememberToolTests
{
    const string Floor = "The floor sensor reads the floor, not the air.";

    [Fact]
    public async Task Add_SavesTheNote_WithTheAgentAsItsSource()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent();

        var answer = await RunJson(rig, $"{{\"action\":\"add\",\"text\":\"{Floor}\"}}", agent);

        var note = Assert.Single(await rig.Get<AgentNoteStore>().ListAsync(agent.Id));
        Assert.Equal(answer.GetProperty("id").GetString(), note.Id);
        Assert.Equal(Floor, note.Text);
        Assert.Equal(AgentNoteSources.Agent, note.Source);
    }

    [Fact]
    public async Task Add_TrimsTheText()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent();

        await RunJson(rig, "{\"action\":\"add\",\"text\":\"  The sauna takes an hour.  \"}", agent);

        var note = Assert.Single(await rig.Get<AgentNoteStore>().ListAsync(agent.Id));
        Assert.Equal("The sauna takes an hour.", note.Text);
    }

    [Fact]
    public async Task Change_ReplacesTheText_AndKeepsTheNote()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent();
        var added = await RunJson(rig, $"{{\"action\":\"add\",\"text\":\"{Floor}\"}}", agent);
        var id = added.GetProperty("id").GetString();

        var answer = await RunJson(rig, $"{{\"action\":\"change\",\"id\":\"{id}\",\"text\":\"The floor sensor reads the air.\"}}", agent);

        Assert.True(answer.GetProperty("ok").GetBoolean());
        var note = Assert.Single(await rig.Get<AgentNoteStore>().ListAsync(agent.Id));
        Assert.Equal(id, note.Id);
        Assert.Equal("The floor sensor reads the air.", note.Text);
        Assert.Equal(AgentNoteSources.Agent, note.Source);
    }

    [Fact]
    public async Task Forget_RemovesTheNote()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent();
        var added = await RunJson(rig, $"{{\"action\":\"add\",\"text\":\"{Floor}\"}}", agent);

        var answer = await RunJson(rig, $"{{\"action\":\"forget\",\"id\":\"{added.GetProperty("id").GetString()}\"}}", agent);

        Assert.True(answer.GetProperty("ok").GetBoolean());
        Assert.Empty(await rig.Get<AgentNoteStore>().ListAsync(agent.Id));
    }

    [Fact]
    public async Task Add_RefusesTheTwentyFirstNote()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent();
        for (var number = 1; number <= AgentNoteRules.MaxNotes; number++)
        {
            await RunJson(rig, $"{{\"action\":\"add\",\"text\":\"Note {number}.\"}}", agent);
        }

        var answer = await RunJson(rig, "{\"action\":\"add\",\"text\":\"One more.\"}", agent);

        Assert.Equal(AgentNoteRules.FullMessage, answer.GetProperty("error").GetString());
        Assert.Equal(AgentNoteRules.MaxNotes, (await rig.Get<AgentNoteStore>().ListAsync(agent.Id)).Count);
    }

    [Fact]
    public async Task Add_RefusesMoreThan1000Characters()
    {
        await using var rig = new AgentRig();
        var text = new string('n', AgentNoteRules.MaxLength + 1);

        var answer = await RunJson(rig, $"{{\"action\":\"add\",\"text\":\"{text}\"}}", AgentRig.WholeHomeAgent());

        Assert.Equal("text is at most 1000 characters.", answer.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Add_RefusesEmptyText()
    {
        await using var rig = new AgentRig();

        var answer = await RunJson(rig, "{\"action\":\"add\",\"text\":\"   \"}", AgentRig.WholeHomeAgent());

        Assert.Equal("text is needed: the note to keep.", answer.GetProperty("error").GetString());
    }

    // A note of another agent is not the agent's to change or forget, even with its id.
    [Fact]
    public async Task ChangeAndForget_RefuseANoteOfAnotherAgent()
    {
        await using var rig = new AgentRig();
        var owner = AgentRig.WholeHomeAgent();
        var other = AgentRig.WholeHomeAgent();
        var added = await RunJson(rig, $"{{\"action\":\"add\",\"text\":\"{Floor}\"}}", owner);
        var id = added.GetProperty("id").GetString();

        var changed = await RunJson(rig, $"{{\"action\":\"change\",\"id\":\"{id}\",\"text\":\"Mine now.\"}}", other);
        var forgotten = await RunJson(rig, $"{{\"action\":\"forget\",\"id\":\"{id}\"}}", other);

        Assert.Equal($"No note '{id}' for this agent.", changed.GetProperty("error").GetString());
        Assert.Equal($"No note '{id}' for this agent.", forgotten.GetProperty("error").GetString());
        Assert.Equal(Floor, Assert.Single(await rig.Get<AgentNoteStore>().ListAsync(owner.Id)).Text);
    }

    [Fact]
    public async Task AnUnknownAction_IsRefused()
    {
        await using var rig = new AgentRig();

        var answer = await RunJson(rig, "{\"action\":\"rename\"}", AgentRig.WholeHomeAgent());

        Assert.Equal("action must be add, change or forget.", answer.GetProperty("error").GetString());
    }

    // A test run answers as a real run would, but nothing is saved.
    [Fact]
    public async Task TestRun_SavesNothing()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent();
        var kept = await RunJson(rig, $"{{\"action\":\"add\",\"text\":\"{Floor}\"}}", agent);
        var id = kept.GetProperty("id").GetString();

        var added = await RunJson(rig, "{\"action\":\"add\",\"text\":\"Only a test.\"}", agent, testRun: true);
        var forgotten = await RunJson(rig, $"{{\"action\":\"forget\",\"id\":\"{id}\"}}", agent, testRun: true);

        Assert.True(added.GetProperty("testRun").GetBoolean());
        Assert.True(forgotten.GetProperty("testRun").GetBoolean());
        var notes = await rig.Get<AgentNoteStore>().ListAsync(agent.Id);
        Assert.Equal([Floor], notes.Select(note => note.Text));
    }

    // The remember tool is in every agent's list, whether or not the agent lists it.
    [Fact]
    public async Task EveryAgent_IsGivenRememberAndAskUser()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent();

        var names = rig.Get<AgentToolbox>().SpecsFor(agent).Select(spec => spec.Name).ToList();

        Assert.Contains("remember", names);
        Assert.Contains("ask_user", names);
    }

    static async Task<JsonElement> RunJson(AgentRig rig, string argumentsJson, Agent agent, bool testRun = false)
    {
        using var arguments = JsonDocument.Parse(argumentsJson);
        var answer = await rig.Tool("remember").RunAsync(arguments.RootElement.Clone(), rig.Context(agent, testRun), CancellationToken.None);

        using var document = JsonDocument.Parse(answer);
        return document.RootElement.Clone();
    }
}
