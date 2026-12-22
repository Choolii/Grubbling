using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.Agents;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Web;

// The handbooks over HTTP: made from entities the home has, with lines the user writes or an agent suggests.
public sealed class HandbookEndpointsTests
{
    [Fact]
    public async Task Create_SavesTheNameAndParts()
    {
        await using var rig = Rig();
        using var client = rig.App.CreateClient();

        var response = await client.PostAsJsonAsync("/api/handbooks", Body("Sauna heat pump", ("climate.sauna_ac", "controls"), ("sensor.sauna_temp", "measures")));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var saved = Assert.Single(await rig.Get<HandbookStore>().ListAsync());
        Assert.Equal("Sauna heat pump", saved.Name);
        Assert.Equal(["climate.sauna_ac", "sensor.sauna_temp"], saved.Parts.Select(part => part.EntityId));
        Assert.Equal(HandbookRoles.Measures, saved.Parts[1].Role);
    }

    [Fact]
    public async Task Create_RefusesAnEntityTheHomeDoesNotHave()
    {
        await using var rig = Rig();
        using var client = rig.App.CreateClient();

        var response = await client.PostAsJsonAsync("/api/handbooks", Body("Sauna", ("sensor.nope", "measures")));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("sensor.nope is not in the home.", await ErrorAsync(response));
        Assert.Empty(await rig.Get<HandbookStore>().ListAsync());
    }

    [Fact]
    public async Task ALine_IsAddedAndRemoved()
    {
        await using var rig = Rig();
        var handbook = await rig.Get<HandbookStore>().CreateAsync("Sauna", [new HandbookPart { EntityId = "climate.sauna_ac" }]);
        using var client = rig.App.CreateClient();

        var added = await client.PostAsJsonAsync($"/api/handbooks/{handbook.Id}/notes", new { text = "Start it with set_hvac_mode." });
        var note = Assert.Single((await rig.Get<HandbookStore>().GetAsync(handbook.Id))!.Notes);
        var removed = await client.DeleteAsync($"/api/handbooks/{handbook.Id}/notes/{note.Id}");

        Assert.Equal(HttpStatusCode.OK, added.StatusCode);
        Assert.Equal("Start it with set_hvac_mode.", note.Text);
        Assert.Equal(HandbookNoteFrom.User, note.From);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Empty((await rig.Get<HandbookStore>().GetAsync(handbook.Id))!.Notes);
    }

    // An agent's line is added when the user uses its suggestion, with the agent's name as where it came from.
    [Fact]
    public async Task UsingAHandbookSuggestion_AddsTheLine()
    {
        await using var rig = Rig();
        var handbook = await rig.Get<HandbookStore>().CreateAsync("Sauna", [new HandbookPart { EntityId = "climate.sauna_ac" }]);
        var suggestion = new AgentSuggestion
        {
            AgentId = "fix01",
            AgentName = "Troubleshooter",
            Kind = AgentSuggestionKinds.Handbook,
            Text = "It needs two tries after a power cut.",
            HandbookId = handbook.Id,
            HandbookName = handbook.Name,
            Reason = "The first call after 03:10 did nothing.",
            CreatedUtc = rig.Time.Now
        };
        await rig.Get<AgentSuggestionStore>().AddAsync(suggestion);
        using var client = rig.App.CreateClient();

        var response = await client.PostAsync($"/api/agents/suggestions/{suggestion.Id}/use", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var note = Assert.Single((await rig.Get<HandbookStore>().GetAsync(handbook.Id))!.Notes);
        Assert.Equal("It needs two tries after a power cut.", note.Text);
        Assert.Equal("Troubleshooter", note.From);
    }

    static AgentRig Rig()
    {
        var rig = new AgentRig();
        rig.Get<StateCache>().Load(
        [
            new EntityState { EntityId = "climate.sauna_ac", State = "off" },
            new EntityState { EntityId = "sensor.sauna_temp", State = "16.8" }
        ]);
        return rig;
    }

    static object Body(string name, params (string EntityId, string Role)[] parts)
    {
        return new { name, parts = parts.Select(part => new { entityId = part.EntityId, role = part.Role }) };
    }

    static async Task<string> ErrorAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("error").GetString()!;
    }
}
