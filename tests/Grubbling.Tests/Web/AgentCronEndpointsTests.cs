using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.Agents;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Web;

// A cron expression on an agent, as the save and the agent's view show it. The fake home is in Europe/Stockholm, and the
// test starts on a Friday at 06:30 there, which is 05:30 UTC.
public sealed class AgentCronEndpointsTests
{
    [Fact]
    public async Task Create_SavesTheCron_AndShowsTheNextRun()
    {
        await using var rig = new AgentRig();
        using var client = rig.App.CreateClient();

        var response = await client.PostAsJsonAsync("/api/agents", Form(cron: "*/15 6-21 * * 1-5", maxRunsPerDay: 96));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("*/15 6-21 * * 1-5", body.GetProperty("agent").GetProperty("cron").GetString());
        Assert.Equal(new DateTimeOffset(2026, 11, 6, 5, 45, 0, TimeSpan.Zero), body.GetProperty("nextRunUtc").GetDateTimeOffset());
    }

    [Fact]
    public async Task Create_RefusesABadCron_AndSavesNothing()
    {
        await using var rig = new AgentRig();
        using var client = rig.App.CreateClient();

        var response = await client.PostAsJsonAsync("/api/agents", Form(cron: "sometimes"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.StartsWith("This is not a cron expression: ", body.GetProperty("error").GetString());
        Assert.Empty(await rig.Get<AgentStore>().ListAsync());
    }

    // The limit is the agent's own, so a cron that runs more often than it may is refused with the count.
    [Fact]
    public async Task Create_RefusesACronOverTheAgentsLimit()
    {
        await using var rig = new AgentRig();
        using var client = rig.App.CreateClient();

        var response = await client.PostAsJsonAsync("/api/agents", Form(cron: "*/10 * * * *", maxRunsPerDay: 24));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(
            "This runs 144 times a day, more than the agent's limit of 24. Raise the limit or pick a sparser schedule.",
            body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Get_ShowsTheNextRunFromTheRows()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent("get_states");
        agent.Schedule = [new AgentSchedule { At = "07:00" }];
        await rig.SaveAgentAsync(agent);
        using var client = rig.App.CreateClient();

        var body = await client.GetFromJsonAsync<JsonElement>($"/api/agents/{agent.Id}");

        Assert.Equal(new DateTimeOffset(2026, 11, 6, 6, 0, 0, TimeSpan.Zero), body.GetProperty("nextRunUtc").GetDateTimeOffset());
    }

    [Fact]
    public async Task Get_ShowsTheNextRunFromTheCron()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent("get_states");
        agent.Cron = "0 7 * * 1";
        await rig.SaveAgentAsync(agent);
        using var client = rig.App.CreateClient();

        var body = await client.GetFromJsonAsync<JsonElement>($"/api/agents/{agent.Id}");

        // Monday 2026-11-09 07:00 in Stockholm is 06:00 UTC.
        Assert.Equal(new DateTimeOffset(2026, 11, 9, 6, 0, 0, TimeSpan.Zero), body.GetProperty("nextRunUtc").GetDateTimeOffset());
    }

    [Fact]
    public async Task Get_OfAPausedAgent_HasNoNextRun()
    {
        await using var rig = new AgentRig();
        var agent = AgentRig.WholeHomeAgent("get_states");
        agent.Cron = "0 7 * * *";
        agent.Status = AgentStatus.Paused;
        await rig.SaveAgentAsync(agent);
        using var client = rig.App.CreateClient();

        var body = await client.GetFromJsonAsync<JsonElement>($"/api/agents/{agent.Id}");

        Assert.Equal(JsonValueKind.Null, body.GetProperty("nextRunUtc").ValueKind);
    }

    static object Form(string cron, int? maxRunsPerDay = null)
    {
        return new
        {
            name = "Heater",
            mission = "Watch the heater.",
            scope = new { wholeHome = true },
            tools = new[] { "get_states" },
            cron,
            maxRunsPerDay
        };
    }
}
