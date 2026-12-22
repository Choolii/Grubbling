using System.Net;
using System.Text.Json;
using Grubbling.Agents;
using Grubbling.Disk;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

// The storage tool measures what fills the disk. It only reads: the AI decides what to suggest.
public sealed class AgentStorageToolTests
{
    const string Voltage = "sensor.plug_voltage";
    const string Temperature = "sensor.bathroom_temperature";

    const string InfluxUrl = "http://influx.test:8086";

    const string RetentionForever = """
        { "results": [ { "statement_id": 0, "series": [ {
            "columns": ["name", "duration", "shardGroupDuration", "replicaN", "default"],
            "values": [ ["autogen", "0s", "168h0m0s", 1, true] ] } ] } ] }
        """;

    // The voltage plug is under two measurements, because its unit was renamed once.
    const string PointCounts = """
        { "results": [ { "statement_id": 0, "series": [
            { "name": "V", "tags": { "domain": "sensor", "entity_id": "plug_voltage" }, "columns": ["time", "count"], "values": [ ["1970-01-01T00:00:00Z", 700] ] },
            { "name": "sensor.plug_voltage", "tags": { "domain": "sensor", "entity_id": "plug_voltage" }, "columns": ["time", "count"], "values": [ ["1970-01-01T00:00:00Z", 200] ] },
            { "name": "°C", "tags": { "domain": "sensor", "entity_id": "bathroom_temperature" }, "columns": ["time", "count"], "values": [ ["1970-01-01T00:00:00Z", 100] ] }
        ] } ] }
        """;

    [Fact]
    public async Task CountsRecorderRowsPerDay_AndNamesTheBiggestWriters()
    {
        await using var rig = HomeRig();

        var answer = await Run(rig, AgentRig.WholeHomeAgent(GetStorageTool.ToolName));

        // 100 changes in 6 hours is 400 a day. The first state of each entity is how it began, not a change.
        var recorder = answer.GetProperty("recorder");
        Assert.Equal(440, recorder.GetProperty("writesPerDay").GetInt32());

        var top = recorder.GetProperty("topWriters")[0];
        Assert.Equal(Voltage, top.GetProperty("entityId").GetString());
        Assert.Equal("voltage", top.GetProperty("kind").GetString());
        Assert.Equal(400, top.GetProperty("perDay").GetInt32());
        Assert.Equal(90.9, top.GetProperty("percent").GetDouble());

        Assert.True(answer.TryGetProperty("disk", out _));
        Assert.False(answer.TryGetProperty("influx", out _));
    }

    [Fact]
    public async Task NamesOnlyEntitiesInTheScope_ButCountsTheWholeHome()
    {
        await using var rig = HomeRig();
        var agent = AgentRig.WholeHomeAgent(GetStorageTool.ToolName);
        agent.Scope = new AgentScope { Areas = ["Bathroom"] };

        var answer = await Run(rig, agent);

        var recorder = answer.GetProperty("recorder");
        Assert.Equal(440, recorder.GetProperty("writesPerDay").GetInt32());
        var names = recorder.GetProperty("topWriters").EnumerateArray().Select(writer => writer.GetProperty("entityId").GetString()).ToList();
        Assert.Equal([Temperature], names);
    }

    [Fact]
    public async Task ReadsInfluxRetention_AndPointsPerEntity()
    {
        await using var rig = HomeRig(influx: true);
        rig.App.InfluxRoutes["/query"] = new FakeRoute(HttpStatusCode.OK, RetentionForever, PointCounts);

        var answer = await Run(rig, AgentRig.WholeHomeAgent(GetStorageTool.ToolName));

        var influx = answer.GetProperty("influx");
        Assert.True(influx.GetProperty("keepsForever").GetBoolean());
        Assert.Equal(4000, influx.GetProperty("pointsPerDay").GetInt32());

        var top = influx.GetProperty("topWriters")[0];
        Assert.Equal(Voltage, top.GetProperty("entityId").GetString());
        Assert.Equal(3600, top.GetProperty("perDay").GetInt32());

        // Only SHOW and SELECT are sent. Grubbling never deletes from InfluxDB.
        var query = Uri.UnescapeDataString(rig.App.InfluxHandler.Query);
        Assert.Contains("SELECT COUNT", query);
        Assert.Contains("db=homeassistant", query);
    }

    [Fact]
    public async Task SaysWhyInfluxCouldNotBeRead_AndStillReadsTheRecorder()
    {
        await using var rig = HomeRig(influx: true);

        var answer = await Run(rig, AgentRig.WholeHomeAgent(GetStorageTool.ToolName));

        Assert.StartsWith("Could not read InfluxDB", answer.GetProperty("influx").GetProperty("error").GetString());
        Assert.Equal(440, answer.GetProperty("recorder").GetProperty("writesPerDay").GetInt32());
    }

    [Fact]
    public void ReadsInfluxFromTheAddonOptions_AndKeepsTheDefaultDatabase()
    {
        var influx = new InfluxSettings();

        InfluxSettings.ParseAddonOptions(influx, """{ "influx_url": " http://a0d7b954-influxdb:8086 ", "influx_database": "", "influx_username": "ha" }""");

        Assert.Equal("http://a0d7b954-influxdb:8086", influx.Url);
        Assert.Equal("homeassistant", influx.Database);
        Assert.Equal("ha", influx.Username);
        Assert.True(influx.IsSet);
    }

    // The voltage sensor is the biggest writer and an instruction uses it, so the top writer says so. The other writer is not needed,
    // and every needed entity is recorded, so nothing is reported as not recorded.
    [Fact]
    public async Task SaysWhichTopWritersTheHomeNeeds_AndReportsNoneMissingFromTheRecorder()
    {
        await using var rig = HomeRig();
        await rig.Get<InstructionStore>().SaveAsync(new Instruction
        {
            Text = "Warn when the voltage drops",
            Status = InstructionStatus.Active,
            Rule = new Rule { Trigger = new RuleTrigger { Type = "state", EntityId = Voltage, Below = 200 } }
        });

        var answer = await Run(rig, AgentRig.WholeHomeAgent(GetStorageTool.ToolName));

        var writers = answer.GetProperty("recorder").GetProperty("topWriters").EnumerateArray().ToList();
        Assert.Equal("Used by the instruction \"Warn when the voltage drops\"", writers[0].GetProperty("neededBy").GetString());
        Assert.False(writers[1].TryGetProperty("neededBy", out _));
        Assert.Empty(answer.GetProperty("notRecorded").EnumerateArray());
    }

    static AgentRig HomeRig(bool influx = false)
    {
        var rig = new AgentRig(changeSettings: settings =>
        {
            if (influx)
            {
                settings.Influx.Url = InfluxUrl;
            }
        });

        rig.SetEntity(Voltage, "230", null, ("device_class", "voltage"));
        rig.SetEntity(Temperature, "22", null, ("device_class", "temperature"));
        rig.SetArea(Temperature, "Bathroom");
        rig.SetHistory(Voltage, Changes(101));
        rig.SetHistory(Temperature, Changes(11));
        return rig;
    }

    static (DateTimeOffset At, string State)[] Changes(int count)
    {
        return Enumerable.Range(0, count)
            .Select(i => (AgentRig.MorningUtc.AddMinutes(-3 * i), i.ToString()))
            .ToArray();
    }

    static async Task<JsonElement> Run(AgentRig rig, Agent agent)
    {
        using var arguments = JsonDocument.Parse("{}");
        var answer = await rig.Tool(GetStorageTool.ToolName).RunAsync(arguments.RootElement.Clone(), rig.Context(agent), CancellationToken.None);

        using var document = JsonDocument.Parse(answer);
        return document.RootElement.Clone();
    }
}
