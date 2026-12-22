using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.Agents;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Web;

// The chat over HTTP: the list of chats, the messages of one agent (reading them marks them read), and what the user writes.
public sealed class AgentChatEndpointsTests
{
    [Fact]
    public async Task ChatList_HasGrubblingFirst_ThenAgentsWithMessages_NewestFirst_ThenTheRest_ByName()
    {
        await using var rig = new AgentRig();
        var sauna = await SavedAsync(rig, "Sauna watch");
        await SavedAsync(rig, "Alarm");
        var bath = await SavedAsync(rig, "Bath");
        await SayAsync(rig, sauna.Id, AgentMessageFrom.Agent, "The sauna is warm.", rig.Time.Now.AddHours(-1));
        await SayAsync(rig, bath.Id, AgentMessageFrom.User, "Is the bath hot?", rig.Time.Now.AddMinutes(-30));
        await rig.Get<AgentNoteStore>().TryAddAsync(new AgentNote { AgentId = sauna.Id, Text = "A note." });
        using var client = rig.App.CreateClient();

        var list = await client.GetFromJsonAsync<JsonElement>("/api/chats");

        var names = list.EnumerateArray().Select(row => row.GetProperty("name").GetString()).ToList();
        Assert.Equal(["Grubbling", "Bath", "Sauna watch", "Alarm"], names);
        var saunaRow = list[2];
        Assert.Equal(sauna.Id, saunaRow.GetProperty("agentId").GetString());
        Assert.Equal(1, saunaRow.GetProperty("unread").GetInt32());
        Assert.Equal(1, saunaRow.GetProperty("noteCount").GetInt32());
        Assert.Equal("agent", saunaRow.GetProperty("lastMessage").GetProperty("from").GetString());
        Assert.Equal("The sauna is warm.", saunaRow.GetProperty("lastMessage").GetProperty("text").GetString());
        Assert.Equal(JsonValueKind.Null, list[3].GetProperty("lastMessage").ValueKind);
    }

    [Fact]
    public async Task Messages_ListsTheChat_OldestFirst_AndMarksTheAgentsMessagesRead()
    {
        await using var rig = new AgentRig();
        var agent = await SavedAsync(rig, "Sauna watch");
        await SayAsync(rig, agent.Id, AgentMessageFrom.Agent, "First.", rig.Time.Now.AddHours(-2));
        await SayAsync(rig, agent.Id, AgentMessageFrom.User, "Second.", rig.Time.Now.AddHours(-1));
        await SayAsync(rig, agent.Id, AgentMessageFrom.Agent, "Third?", rig.Time.Now.AddMinutes(-30), isQuestion: true);
        using var client = rig.App.CreateClient();

        var chat = await client.GetFromJsonAsync<JsonElement>($"/api/agents/{agent.Id}/messages");
        var unreadAfter = (await client.GetFromJsonAsync<JsonElement>("/api/chats"))[0].GetProperty("unread").GetInt32();

        Assert.Equal(agent.Id, chat.GetProperty("agentId").GetString());
        Assert.Equal("Sauna watch", chat.GetProperty("name").GetString());
        Assert.False(chat.GetProperty("busy").GetBoolean());
        var messages = chat.GetProperty("messages").EnumerateArray().ToList();
        Assert.Equal(["First.", "Second.", "Third?"], messages.Select(message => message.GetProperty("text").GetString()));
        Assert.True(messages[2].GetProperty("isQuestion").GetBoolean());
        Assert.Equal(0, unreadAfter);
    }

    [Fact]
    public async Task Messages_UnknownAgent_IsNotFound()
    {
        await using var rig = new AgentRig();
        using var client = rig.App.CreateClient();

        var response = await client.GetAsync("/api/agents/nope0000/messages");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Send_SavesTheMessage_QueuesAChatRun_AndReturns202()
    {
        await using var rig = new AgentRig();
        var agent = await SavedAsync(rig, "Sauna watch");
        using var client = rig.App.CreateClient();

        var response = await client.PostAsJsonAsync($"/api/agents/{agent.Id}/messages", new { text = "  Is the sauna on?  " });

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Is the sauna on?", body.GetProperty("text").GetString());
        Assert.Equal("user", body.GetProperty("from").GetString());
        Assert.False(body.GetProperty("isQuestion").GetBoolean());
        Assert.Equal(1, rig.Get<AgentQueue>().Waiting);
        Assert.True(rig.Get<AgentQueue>().IsBusy(agent.Id));
    }

    // A busy agent gets the message saved, and its run answers when it ends. No second run is queued now.
    [Fact]
    public async Task Send_ToABusyAgent_SavesTheMessage_ButQueuesNothingNow()
    {
        await using var rig = new AgentRig();
        var agent = await SavedAsync(rig, "Sauna watch");
        rig.Get<AgentQueue>().TryReserve(agent.Id);
        using var client = rig.App.CreateClient();

        var response = await client.PostAsJsonAsync($"/api/agents/{agent.Id}/messages", new { text = "Hello?" });

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(0, rig.Get<AgentQueue>().Waiting);
        Assert.Single(await rig.Get<AgentMessageStore>().ListAsync(agent.Id));
    }

    // A paused agent still answers the chat.
    [Fact]
    public async Task Send_ToAPausedAgent_StillQueuesARun()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent();
        agent.Status = AgentStatus.Paused;
        await rig.SaveAgentAsync(agent);
        using var client = rig.App.CreateClient();

        var response = await client.PostAsJsonAsync($"/api/agents/{agent.Id}/messages", new { text = "Hello?" });

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(1, rig.Get<AgentQueue>().Waiting);
    }

    [Fact]
    public async Task Send_EmptyText_IsBadRequest()
    {
        await using var rig = new AgentRig();
        var agent = await SavedAsync(rig, "Sauna watch");
        using var client = rig.App.CreateClient();

        var response = await client.PostAsJsonAsync($"/api/agents/{agent.Id}/messages", new { text = "   " });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("text is needed: what you want to say to the agent.", body.GetProperty("error").GetString());
        Assert.Equal(0, rig.Get<AgentQueue>().Waiting);
    }

    [Fact]
    public async Task Send_MoreThan2000Characters_IsBadRequest()
    {
        await using var rig = new AgentRig();
        var agent = await SavedAsync(rig, "Sauna watch");
        using var client = rig.App.CreateClient();

        var response = await client.PostAsJsonAsync($"/api/agents/{agent.Id}/messages", new { text = new string('a', 2001) });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(await rig.Get<AgentMessageStore>().ListAsync(agent.Id));
    }

    [Fact]
    public async Task Send_UnknownAgent_IsNotFound()
    {
        await using var rig = new AgentRig();
        using var client = rig.App.CreateClient();

        var response = await client.PostAsJsonAsync("/api/agents/nope0000/messages", new { text = "Hello?" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // The chat lists the agent's open suggestions and the ones decided in the last 7 days, oldest first. An older decision,
    // a test run's suggestion and another agent's suggestion are left out.
    [Fact]
    public async Task Messages_ListTheAgentsSuggestions_WithTheRecentlyDecidedOnes()
    {
        await using var rig = new AgentRig();
        var agent = await SavedAsync(rig, "Sauna watch");
        var other = await SavedAsync(rig, "Alarm");
        var store = rig.Get<AgentSuggestionStore>();
        var now = rig.Time.Now;
        await store.AddAsync(Suggestion(agent.Id, "The floor takes 2 hours.", AgentSuggestionStatus.Open, now.AddHours(-3)));
        await store.AddAsync(Suggestion(agent.Id, "The bathroom takes 3 hours.", AgentSuggestionStatus.Used, now.AddDays(-2), now.AddDays(-1)));
        await store.AddAsync(Suggestion(agent.Id, "The garage door is loud.", AgentSuggestionStatus.Dismissed, now.AddDays(-10), now.AddDays(-8)));
        await store.AddAsync(Suggestion(agent.Id, "The hall light stays on.", AgentSuggestionStatus.Open, now.AddHours(-1), testRun: true));
        await store.AddAsync(Suggestion(other.Id, "The alarm is armed.", AgentSuggestionStatus.Open, now.AddHours(-1)));
        using var client = rig.App.CreateClient();

        var chat = await client.GetFromJsonAsync<JsonElement>($"/api/agents/{agent.Id}/messages");

        var shown = chat.GetProperty("suggestions").EnumerateArray().ToList();
        Assert.Equal(["The bathroom takes 3 hours.", "The floor takes 2 hours."], shown.Select(item => item.GetProperty("text").GetString()));
        Assert.Equal(["used", "open"], shown.Select(item => item.GetProperty("status").GetString()));
        Assert.Equal("memory", shown[0].GetProperty("kind").GetString());
        Assert.Equal("The sauna was cold until 09:00.", shown[0].GetProperty("reason").GetString());
        Assert.Equal(now.AddHours(-3), shown[1].GetProperty("createdUtc").GetDateTimeOffset());
    }

    static AgentSuggestion Suggestion(
        string agentId,
        string text,
        string status,
        DateTimeOffset created,
        DateTimeOffset? decided = null,
        bool testRun = false)
    {
        return new AgentSuggestion
        {
            AgentId = agentId,
            AgentName = "Sauna watch",
            RunId = "run0001",
            Kind = AgentSuggestionKinds.Memory,
            Text = text,
            Reason = "The sauna was cold until 09:00.",
            Status = status,
            DecidedUtc = decided,
            TestRun = testRun,
            CreatedUtc = created
        };
    }

    static async Task<Agent> SavedAsync(AgentRig rig, string name)
    {
        var agent = AgentRig.WholeHomeAgent();
        agent.Name = name;
        await rig.SaveAgentAsync(agent);
        return agent;
    }

    static async Task SayAsync(AgentRig rig, string agentId, string from, string text, DateTimeOffset at, bool isQuestion = false)
    {
        await rig.Get<AgentMessageStore>().AddAsync(new AgentMessage
        {
            AgentId = agentId,
            From = from,
            Text = text,
            TimeUtc = at,
            IsQuestion = isQuestion,
            RunId = from == AgentMessageFrom.Agent ? "run0001" : null
        });
    }
}
