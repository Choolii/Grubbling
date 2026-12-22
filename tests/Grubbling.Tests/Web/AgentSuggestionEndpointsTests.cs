using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.Agents;
using Grubbling.HomeModel;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Web;

// The suggestions over HTTP: the open ones, and the user's answer to each.
public sealed class AgentSuggestionEndpointsTests
{
    [Fact]
    public async Task List_ShowsTheOpenOnes_NewestFirst_WithTheAgentsName()
    {
        await using var rig = new AgentRig();
        var store = rig.Get<AgentSuggestionStore>();
        var older = Suggestion("The floor takes 2 hours.", rig.Time.Now.AddHours(-2));
        var newer = Suggestion("The bathroom takes 3 hours.", rig.Time.Now.AddHours(-1));
        var dismissed = Suggestion("The garage door is loud.", rig.Time.Now);
        await store.AddAsync(older);
        await store.AddAsync(newer);
        await store.AddAsync(dismissed);
        await store.SetStatusAsync(dismissed.Id, AgentSuggestionStatus.Dismissed);
        using var client = rig.App.CreateClient();

        var list = await client.GetFromJsonAsync<JsonElement>("/api/agents/suggestions");

        var texts = list.EnumerateArray().Select(item => item.GetProperty("text").GetString()).ToList();
        Assert.Equal(["The bathroom takes 3 hours.", "The floor takes 2 hours."], texts);
        Assert.Equal("Sauna watch", list[0].GetProperty("agentName").GetString());
    }

    [Fact]
    public async Task Use_OnANote_SavesItIntoTheHomesMemory()
    {
        await using var rig = new AgentRig();
        var suggestion = Suggestion("The floor takes 2 hours to warm up.", rig.Time.Now, entityId: "switch.floor_heat");
        await rig.Get<AgentSuggestionStore>().AddAsync(suggestion);
        using var client = rig.App.CreateClient();

        var response = await client.PostAsync($"/api/agents/suggestions/{suggestion.Id}/use", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var note = Assert.Single((await rig.Get<HomeStore>().LoadAsync()).Notes);
        Assert.Equal("The floor takes 2 hours to warm up.", note.Text);
        Assert.Equal("switch.floor_heat", note.EntityId);
        Assert.Equal(AgentSuggestionStatus.Used, (await rig.Get<AgentSuggestionStore>().GetAsync(suggestion.Id))!.Status);
    }

    // The page hands an instruction's text to the Instructions tab, where the user saves it. The server only marks it.
    [Fact]
    public async Task Use_OnAnInstruction_OnlyMarksItUsed()
    {
        await using var rig = new AgentRig();
        var suggestion = Suggestion("Floor heat on at 05:30 on cold days.", rig.Time.Now, kind: AgentSuggestionKinds.Instruction);
        await rig.Get<AgentSuggestionStore>().AddAsync(suggestion);
        using var client = rig.App.CreateClient();

        var response = await client.PostAsync($"/api/agents/suggestions/{suggestion.Id}/use", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty((await rig.Get<HomeStore>().LoadAsync()).Notes);
        Assert.Equal(AgentSuggestionStatus.Used, (await rig.Get<AgentSuggestionStore>().GetAsync(suggestion.Id))!.Status);
    }

    [Fact]
    public async Task Dismiss_MarksItDismissed()
    {
        await using var rig = new AgentRig();
        var suggestion = Suggestion("The floor takes 2 hours to warm up.", rig.Time.Now);
        await rig.Get<AgentSuggestionStore>().AddAsync(suggestion);
        using var client = rig.App.CreateClient();

        var response = await client.PostAsync($"/api/agents/suggestions/{suggestion.Id}/dismiss", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(AgentSuggestionStatus.Dismissed, (await rig.Get<AgentSuggestionStore>().GetAsync(suggestion.Id))!.Status);
        Assert.Empty((await rig.Get<HomeStore>().LoadAsync()).Notes);
    }

    [Fact]
    public async Task AnUnknownId_Is404_ForUseAndDismiss()
    {
        await using var rig = new AgentRig();
        using var client = rig.App.CreateClient();

        var use = await client.PostAsync("/api/agents/suggestions/nope0001/use", null);
        var dismiss = await client.PostAsync("/api/agents/suggestions/nope0001/dismiss", null);

        Assert.Equal(HttpStatusCode.NotFound, use.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, dismiss.StatusCode);
    }

    // An answer is given once. A second click on a note would put it into the memory twice.
    [Fact]
    public async Task AnAnsweredSuggestion_CannotBeAnsweredAgain()
    {
        await using var rig = new AgentRig();
        var suggestion = Suggestion("The floor takes 2 hours to warm up.", rig.Time.Now);
        await rig.Get<AgentSuggestionStore>().AddAsync(suggestion);
        using var client = rig.App.CreateClient();
        await client.PostAsync($"/api/agents/suggestions/{suggestion.Id}/use", null);

        var again = await client.PostAsync($"/api/agents/suggestions/{suggestion.Id}/use", null);
        var dismiss = await client.PostAsync($"/api/agents/suggestions/{suggestion.Id}/dismiss", null);

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, dismiss.StatusCode);
        Assert.Single((await rig.Get<HomeStore>().LoadAsync()).Notes);
    }

    // Two clicks at once must save the note once.
    [Fact]
    public async Task TwoUsesAtOnce_SaveTheNoteOnce()
    {
        await using var rig = new AgentRig();
        var suggestion = Suggestion("The floor takes 2 hours to warm up.", rig.Time.Now);
        await rig.Get<AgentSuggestionStore>().AddAsync(suggestion);
        using var client = rig.App.CreateClient();

        var answers = await Task.WhenAll(
            client.PostAsync($"/api/agents/suggestions/{suggestion.Id}/use", null),
            client.PostAsync($"/api/agents/suggestions/{suggestion.Id}/use", null));

        Assert.Equal(1, answers.Count(answer => answer.StatusCode == HttpStatusCode.OK));
        Assert.Single((await rig.Get<HomeStore>().LoadAsync()).Notes);
    }

    static AgentSuggestion Suggestion(string text, DateTimeOffset created, string kind = AgentSuggestionKinds.Memory, string? entityId = null)
    {
        return new AgentSuggestion
        {
            AgentId = "sauna01",
            AgentName = "Sauna watch",
            RunId = "run0001",
            Kind = kind,
            Text = text,
            EntityId = entityId,
            Reason = "The sauna was cold until 09:00.",
            CreatedUtc = created
        };
    }
}
