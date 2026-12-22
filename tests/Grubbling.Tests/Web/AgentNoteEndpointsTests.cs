using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.Agents;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Web;

// The agent's notes over HTTP: the list with its limits, the user's add, change and forget, and what a delete of the agent drops.
public sealed class AgentNoteEndpointsTests
{
    [Fact]
    public async Task List_ShowsTheNotes_OldestFirst_WithTheLimits()
    {
        await using var rig = new AgentRig();
        var agent = await SavedAsync(rig);
        await rig.Get<AgentNoteStore>().TryAddAsync(new AgentNote { AgentId = agent.Id, Text = "The floor takes 2 hours.", Source = AgentNoteSources.Agent });
        await rig.Get<AgentNoteStore>().TryAddAsync(new AgentNote { AgentId = agent.Id, Text = "I prefer 21 degrees.", Source = AgentNoteSources.User });
        using var client = rig.App.CreateClient();

        var body = await client.GetFromJsonAsync<JsonElement>($"/api/agents/{agent.Id}/notes");

        Assert.Equal(agent.Id, body.GetProperty("agentId").GetString());
        Assert.Equal("Sauna watch", body.GetProperty("name").GetString());
        Assert.Equal(AgentNoteRules.MaxNotes, body.GetProperty("maxNotes").GetInt32());
        Assert.Equal(AgentNoteRules.MaxLength, body.GetProperty("maxLength").GetInt32());
        var notes = body.GetProperty("notes").EnumerateArray().ToList();
        Assert.Equal(["The floor takes 2 hours.", "I prefer 21 degrees."], notes.Select(note => note.GetProperty("text").GetString()));
        Assert.Equal(["agent", "user"], notes.Select(note => note.GetProperty("source").GetString()));
        Assert.False(notes[0].TryGetProperty("agentId", out _));
    }

    [Fact]
    public async Task Add_SavesTheNote_WithTheUserAsItsSource_AndReturns201()
    {
        await using var rig = new AgentRig();
        var agent = await SavedAsync(rig);
        using var client = rig.App.CreateClient();

        var response = await client.PostAsJsonAsync($"/api/agents/{agent.Id}/notes", new { text = "  Stay quiet after 22:00.  " });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Stay quiet after 22:00.", body.GetProperty("text").GetString());
        Assert.Equal("user", body.GetProperty("source").GetString());
        var saved = Assert.Single(await rig.Get<AgentNoteStore>().ListAsync(agent.Id));
        Assert.Equal(body.GetProperty("id").GetString(), saved.Id);
    }

    [Fact]
    public async Task Add_RefusesEmptyText_AndTooLongText()
    {
        await using var rig = new AgentRig();
        var agent = await SavedAsync(rig);
        using var client = rig.App.CreateClient();

        var empty = await client.PostAsJsonAsync($"/api/agents/{agent.Id}/notes", new { text = " " });
        var tooLong = await client.PostAsJsonAsync($"/api/agents/{agent.Id}/notes", new { text = new string('n', 1001) });

        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal("text is at most 1000 characters.", (await tooLong.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString());
        Assert.Empty(await rig.Get<AgentNoteStore>().ListAsync(agent.Id));
    }

    [Fact]
    public async Task Add_RefusesTheTwentyFirstNote()
    {
        await using var rig = new AgentRig();
        var agent = await SavedAsync(rig);
        for (var number = 1; number <= AgentNoteRules.MaxNotes; number++)
        {
            await rig.Get<AgentNoteStore>().TryAddAsync(new AgentNote { AgentId = agent.Id, Text = $"Note {number}." });
        }
        using var client = rig.App.CreateClient();

        var response = await client.PostAsJsonAsync($"/api/agents/{agent.Id}/notes", new { text = "One more." });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(AgentNoteRules.FullMessage, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString());
    }

    [Fact]
    public async Task Change_ReplacesTheText_KeepsTheSource_AndReturns200()
    {
        await using var rig = new AgentRig();
        var agent = await SavedAsync(rig);
        var note = new AgentNote { AgentId = agent.Id, Text = "Old text.", Source = AgentNoteSources.Agent };
        await rig.Get<AgentNoteStore>().TryAddAsync(note);
        using var client = rig.App.CreateClient();

        var response = await client.PutAsJsonAsync($"/api/agents/{agent.Id}/notes/{note.Id}", new { text = "New text." });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("New text.", body.GetProperty("text").GetString());
        Assert.Equal("agent", body.GetProperty("source").GetString());
    }

    [Fact]
    public async Task Change_UnknownNote_IsNotFound()
    {
        await using var rig = new AgentRig();
        var agent = await SavedAsync(rig);
        using var client = rig.App.CreateClient();

        var response = await client.PutAsJsonAsync($"/api/agents/{agent.Id}/notes/nope0000", new { text = "New text." });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Forget_RemovesTheNote_AndReturns204_ThenNotFound()
    {
        await using var rig = new AgentRig();
        var agent = await SavedAsync(rig);
        var note = new AgentNote { AgentId = agent.Id, Text = "Forget me." };
        await rig.Get<AgentNoteStore>().TryAddAsync(note);
        using var client = rig.App.CreateClient();

        var first = await client.DeleteAsync($"/api/agents/{agent.Id}/notes/{note.Id}");
        var second = await client.DeleteAsync($"/api/agents/{agent.Id}/notes/{note.Id}");

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, second.StatusCode);
        Assert.Empty(await rig.Get<AgentNoteStore>().ListAsync(agent.Id));
    }

    [Fact]
    public async Task UnknownAgent_IsNotFound()
    {
        await using var rig = new AgentRig();
        using var client = rig.App.CreateClient();

        var list = await client.GetAsync("/api/agents/nope0000/notes");
        var add = await client.PostAsJsonAsync("/api/agents/nope0000/notes", new { text = "Hello." });

        Assert.Equal(HttpStatusCode.NotFound, list.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, add.StatusCode);
    }

    // Deleting an agent drops its notes and its chat with it.
    [Fact]
    public async Task DeletingAnAgent_DropsItsNotesAndItsChat()
    {
        await using var rig = new AgentRig();
        var agent = await SavedAsync(rig);
        await rig.Get<AgentNoteStore>().TryAddAsync(new AgentNote { AgentId = agent.Id, Text = "A note." });
        await rig.Get<AgentMessageStore>().AddAsync(new AgentMessage { AgentId = agent.Id, Text = "Hello.", TimeUtc = rig.Time.Now });
        using var client = rig.App.CreateClient();

        var response = await client.DeleteAsync($"/api/agents/{agent.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await rig.Get<AgentNoteStore>().ListAsync(agent.Id));
        Assert.Empty(await rig.Get<AgentMessageStore>().ListAsync(agent.Id));
    }

    // The always-on tools are not offered on the Agents page, since every agent has them.
    [Fact]
    public async Task ToolList_LeavesOutTheAlwaysOnTools()
    {
        await using var rig = new AgentRig();
        using var client = rig.App.CreateClient();

        var tools = await client.GetFromJsonAsync<JsonElement>("/api/agents/tools");

        var names = tools.EnumerateArray().Select(tool => tool.GetProperty("name").GetString()).ToList();
        Assert.Contains("get_states", names);
        Assert.DoesNotContain("remember", names);
        Assert.DoesNotContain("ask_user", names);
    }

    static async Task<Agent> SavedAsync(AgentRig rig)
    {
        var agent = AgentRig.WholeHomeAgent();
        agent.Name = "Sauna watch";
        await rig.SaveAgentAsync(agent);
        return agent;
    }
}
