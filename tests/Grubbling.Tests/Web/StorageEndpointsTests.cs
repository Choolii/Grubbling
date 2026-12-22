using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.Agents;
using Grubbling.DayPlans;
using Grubbling.Disk;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Web;

// The storage page's endpoints. They read the home and ask about disabling, and never change or delete anything.
public sealed class StorageEndpointsTests : IAsyncDisposable
{
    const string Heater = "switch.water_heater";
    const string Voltage = "sensor.plug_voltage";
    const string Outdoor = "sensor.outdoor_temperature";

    readonly AgentRig rig = new();

    // The heater is needed by an instruction but is not in the recorder's history. The voltage sensor is in it.
    [Fact]
    public async Task Summary_ListsNeededEntitiesThatTheRecorderLeavesOut()
    {
        await SetHomeAsync();
        using var client = rig.App.CreateClient();

        var summary = await client.GetFromJsonAsync<JsonElement>("/api/storage/summary");

        var missing = Assert.Single(summary.GetProperty("notRecorded").EnumerateArray());
        Assert.Equal(Heater, missing.GetProperty("entityId").GetString());
        Assert.Equal("Used by the instruction \"Heat the water\"", missing.GetProperty("neededBy").GetString());
        Assert.Equal(JsonValueKind.Null, summary.GetProperty("influx").ValueKind);
    }

    [Fact]
    public async Task Summary_ShowsTheDailyTrend_OldestFirst()
    {
        await SetHomeAsync();
        var history = rig.Get<StorageHistory>();
        await history.SaveDayAsync(new StorageReading(new DateOnly(2026, 12, 5), 61, 18, 120, null));
        await history.SaveDayAsync(new StorageReading(new DateOnly(2026, 12, 4), 60, 19, 110, null));
        using var client = rig.App.CreateClient();

        var summary = await client.GetFromJsonAsync<JsonElement>("/api/storage/summary");

        var trend = summary.GetProperty("trend").EnumerateArray().ToList();
        Assert.Equal(2, trend.Count);
        Assert.Equal("2026-12-04", trend[0].GetProperty("date").GetString());
        Assert.Equal(61, trend[1].GetProperty("usedPercent").GetDouble());
    }

    [Fact]
    public async Task Entities_TellWhatIsNeededAndWhatTheRecorderKeeps()
    {
        await SetHomeAsync();
        using var client = rig.App.CreateClient();

        var rows = await client.GetFromJsonAsync<JsonElement>("/api/storage/entities");

        var voltage = RowOf(rows, Voltage);
        Assert.True(voltage.GetProperty("recorded").GetBoolean());
        Assert.Equal(JsonValueKind.Null, voltage.GetProperty("neededBy").ValueKind);
        Assert.Equal(400, voltage.GetProperty("recorderPerDay").GetInt32());

        var heater = RowOf(rows, Heater);
        Assert.False(heater.GetProperty("recorded").GetBoolean());
        Assert.Equal("Used by the instruction \"Heat the water\"", heater.GetProperty("neededBy").GetString());
    }

    // A watched entity is needed by the day plan, so the disable request is refused with the reason.
    [Fact]
    public async Task Disable_RefusesAWatchedEntity_WithTheReason()
    {
        rig.SetEntity(Outdoor, "4", null, ("device_class", "temperature"));
        await rig.Get<DayPlanStore>().SaveAsync(PlanWatching(Outdoor));
        using var client = rig.App.CreateClient();

        var response = await client.PostAsJsonAsync("/api/storage/disable", new { entityId = Outdoor });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Watched by the day plan", body.GetProperty("neededBy").GetString());
        Assert.Empty(await rig.Get<AgentActionStore>().ListPendingAsync());
    }

    [Fact]
    public async Task Disable_AsksTheUser_ForAnEntityNothingNeeds()
    {
        rig.SetEntity(Voltage, "230", null, ("device_class", "voltage"));
        using var client = rig.App.CreateClient();

        var response = await client.PostAsJsonAsync("/api/storage/disable", new { entityId = Voltage });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Single(await rig.Get<AgentActionStore>().ListPendingAsync());
    }

    // The page asks for the purge and the user approves it: the request names the page's own agent, and the approval runs the
    // dry run, since the approval re-checks the rules for that agent.
    [Fact]
    public async Task Purge_ThenApprove_OnTheStoragePage_GivesTheDryRunOutcome()
    {
        await using var dry = new AgentRig(changeSettings: settings => settings.DryRun = true);
        dry.SetEntity(Voltage, "230", null, ("device_class", "voltage"));
        using var client = dry.App.CreateClient();

        var asked = await client.PostAsJsonAsync("/api/storage/purge", new { entityId = Voltage, keepDays = 7 });

        Assert.Equal(HttpStatusCode.OK, asked.StatusCode);
        var waiting = Assert.Single(await dry.Get<AgentActionStore>().ListPendingAsync());
        Assert.Equal(StoragePageAgent.Id, waiting.AgentId);
        Assert.Equal(AgentActionServices.PurgeHistory, waiting.Service);

        var reply = await client.PostAsync($"/api/agents/actions/{waiting.Id}/approve", null);

        Assert.Equal(HttpStatusCode.OK, reply.StatusCode);
        var body = await reply.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal($"Dry run: the history of {Voltage} older than 7 days would have been cleared.", body.GetProperty("outcome").GetString());
    }

    [Fact]
    public async Task Disable_ThenApprove_OnTheStoragePage_GivesTheDryRunOutcome()
    {
        await using var dry = new AgentRig(changeSettings: settings => settings.DryRun = true);
        dry.SetEntity(Voltage, "230", null, ("device_class", "voltage"));
        using var client = dry.App.CreateClient();

        var asked = await client.PostAsJsonAsync("/api/storage/disable", new { entityId = Voltage });

        Assert.Equal(HttpStatusCode.OK, asked.StatusCode);
        var waiting = Assert.Single(await dry.Get<AgentActionStore>().ListPendingAsync());
        var reply = await client.PostAsync($"/api/agents/actions/{waiting.Id}/approve", null);

        var body = await reply.Content.ReadFromJsonAsync<JsonElement>();
        Assert.StartsWith($"Dry run: {Voltage} would have been disabled.", body.GetProperty("outcome").GetString());
    }

    // The Storage tab shows what the request would do, with the days kept, and the page's own agent name.
    [Fact]
    public async Task Requests_ShowThePurgeAndItsDays_ForTheStorageTab()
    {
        rig.SetEntity(Voltage, "230", null, ("device_class", "voltage"));
        using var client = rig.App.CreateClient();
        await client.PostAsJsonAsync("/api/storage/purge", new { entityId = Voltage, keepDays = 14 });

        var waiting = await client.GetFromJsonAsync<JsonElement>("/api/agents/actions");

        var request = Assert.Single(waiting.EnumerateArray());
        Assert.Equal("Storage page", request.GetProperty("agentName").GetString());
        Assert.Equal(Voltage, request.GetProperty("entityId").GetString());
        Assert.Equal(14, request.GetProperty("keepDays").GetInt32());
        Assert.Equal($"{Voltage}: clear the history older than 14 days", request.GetProperty("what").GetString());
    }

    [Fact]
    public async Task Purge_RefusesKeepDaysOutOfRange_WithoutAsking()
    {
        rig.SetEntity(Voltage, "230", null, ("device_class", "voltage"));
        using var client = rig.App.CreateClient();

        var response = await client.PostAsJsonAsync("/api/storage/purge", new { entityId = Voltage, keepDays = 1 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(await rig.Get<AgentActionStore>().ListPendingAsync());
    }

    // A needed entity is refused with the reason, as for a disable.
    [Fact]
    public async Task Purge_RefusesAWatchedEntity_WithTheReason()
    {
        rig.SetEntity(Outdoor, "4", null, ("device_class", "temperature"));
        await rig.Get<DayPlanStore>().SaveAsync(PlanWatching(Outdoor));
        using var client = rig.App.CreateClient();

        var response = await client.PostAsJsonAsync("/api/storage/purge", new { entityId = Outdoor, keepDays = 7 });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Watched by the day plan", body.GetProperty("neededBy").GetString());
        Assert.Empty(await rig.Get<AgentActionStore>().ListPendingAsync());
    }

    // The heater is in the home and in an instruction, but the recorder has no history for it. Voltage has history.
    async Task SetHomeAsync()
    {
        rig.SetEntity(Heater, "off", null, ("device_class", "power"));
        rig.SetEntity(Voltage, "230", null, ("device_class", "voltage"));
        rig.SetHistory(Voltage, Changes(101));
        await rig.Get<InstructionStore>().SaveAsync(new Instruction
        {
            Text = "Heat the water",
            Status = InstructionStatus.Active,
            Goal = new Goal { EntityId = Heater }
        });
    }

    static (DateTimeOffset At, string State)[] Changes(int count)
    {
        return Enumerable.Range(0, count)
            .Select(i => (AgentRig.MorningUtc.AddMinutes(-3 * i), i.ToString()))
            .ToArray();
    }

    static JsonElement RowOf(JsonElement rows, string entityId)
    {
        foreach (var row in rows.EnumerateArray())
        {
            if (row.GetProperty("entityId").GetString() == entityId)
            {
                return row;
            }
        }

        throw new InvalidOperationException($"No row for {entityId}.");
    }

    static DayPlan PlanWatching(string entityId)
    {
        return new DayPlan(
            Day: new DateOnly(2026, 11, 6),
            MadeAtUtc: AgentRig.MorningUtc,
            Trigger: "First plan",
            Outlook: "Cold later.",
            Steps: [],
            Struck: [],
            Watch: [new DayPlanWatch(entityId, Below: null, Above: 20, Reason: "A warm day would change the plan.")],
            FromAi: true,
            ModelName: null,
            PriceFingerprint: "prices",
            AdjustmentsKey: "abc12345:1");
    }

    public async ValueTask DisposeAsync()
    {
        await rig.DisposeAsync();
    }
}
