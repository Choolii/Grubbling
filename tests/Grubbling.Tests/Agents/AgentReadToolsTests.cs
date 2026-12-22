using System.Text.Json;
using Grubbling.Agents;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

// The read tools that look at the home: entities, their states and their history. Each one answers only about the scope.
public sealed class AgentReadToolsTests
{
    const string Floor = "switch.floor_heat";
    const string Water = "switch.water_heater";
    const string Outdoor = "sensor.outdoor";

    [Fact]
    public async Task FindEntities_FindsByNameWithinTheScope()
    {
        await using var rig = HomeRig();
        var agent = AgentRig.WholeHomeAgent("find_entities");

        var answer = await Run(rig, "find_entities", "{\"query\":\"heat\"}", agent);

        Assert.Equal(2, answer.GetProperty("count").GetInt32());
        var names = answer.GetProperty("entities").EnumerateArray().Select(entity => entity.GetProperty("entityId").GetString()).ToList();
        Assert.Equal([Floor, Water], names);
    }

    // On the user's home the agent asked for "bastustuga temperature" and found nothing, since the words were matched as one.
    [Fact]
    public async Task FindEntities_MatchesEachWord_InTheIdOrTheName()
    {
        await using var rig = HomeRig();

        var answer = await Run(rig, "find_entities", "{\"query\":\"temperature outdoor\"}", AgentRig.WholeHomeAgent("find_entities"));

        Assert.Equal(1, answer.GetProperty("count").GetInt32());
        Assert.Equal("Outdoor temperature", answer.GetProperty("entities")[0].GetProperty("name").GetString());
    }

    [Fact]
    public async Task FindEntities_OnlyListsWhatTheScopeCovers()
    {
        await using var rig = HomeRig();
        var agent = Bathroom("find_entities");

        var answer = await Run(rig, "find_entities", "{}", agent);

        Assert.Equal(1, answer.GetProperty("count").GetInt32());
        Assert.Equal(Floor, answer.GetProperty("entities")[0].GetProperty("entityId").GetString());
    }

    [Fact]
    public async Task FindEntities_ShowsTheRoomUnitAndState()
    {
        await using var rig = HomeRig();

        var answer = await Run(rig, "find_entities", "{\"query\":\"outdoor\"}", AgentRig.WholeHomeAgent("find_entities"));

        var entity = answer.GetProperty("entities")[0];
        Assert.Equal("Outdoor temperature", entity.GetProperty("name").GetString());
        Assert.Equal("Utility", entity.GetProperty("area").GetString());
        Assert.Equal("-3.5", entity.GetProperty("state").GetString());
        Assert.Equal("°C", entity.GetProperty("unit").GetString());
    }

    [Fact]
    public async Task FindEntities_FiltersByDomainAndRoom()
    {
        await using var rig = HomeRig();
        var agent = AgentRig.WholeHomeAgent("find_entities");

        var byDomain = await Run(rig, "find_entities", "{\"domain\":\"sensor\"}", agent);
        var byRoom = await Run(rig, "find_entities", "{\"area\":\"utility\"}", agent);

        Assert.Equal(Outdoor, byDomain.GetProperty("entities")[0].GetProperty("entityId").GetString());
        Assert.Equal(2, byRoom.GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task FindEntities_ListsAtMost50_ButCountsAll()
    {
        await using var rig = new AgentRig();
        for (var index = 0; index < 60; index++)
        {
            rig.SetEntity($"light.spot_{index:00}", "on");
        }

        var answer = await Run(rig, "find_entities", "{\"domain\":\"light\"}", AgentRig.WholeHomeAgent("find_entities"));

        Assert.Equal(60, answer.GetProperty("count").GetInt32());
        Assert.Equal(FindEntitiesTool.MaxEntities, answer.GetProperty("entities").GetArrayLength());
    }

    [Fact]
    public async Task GetStates_ReturnsTheStateAndTheMainAttributes()
    {
        await using var rig = HomeRig();

        var answer = await Run(rig, "get_states", $"{{\"entityIds\":[\"{Outdoor}\"]}}", AgentRig.WholeHomeAgent("get_states"));

        var state = answer.GetProperty("states")[0];
        Assert.Equal("-3.5", state.GetProperty("state").GetString());
        Assert.Equal("°C", state.GetProperty("unit").GetString());
        Assert.Equal("temperature", state.GetProperty("attributes").GetProperty("device_class").GetString());
        Assert.Equal("2026-11-06 05:30", state.GetProperty("lastChanged").GetString());
    }

    [Fact]
    public async Task GetStates_RefusesAnEntityOutsideTheScope()
    {
        await using var rig = HomeRig();

        var answer = await Run(rig, "get_states", $"{{\"entityIds\":[\"{Floor}\",\"{Water}\"]}}", Bathroom("get_states"));

        Assert.Equal($"{Water} is not in this agent's scope", answer.GetProperty("error").GetString());
    }

    [Fact]
    public async Task GetStates_GivesErrorTextForBadArguments()
    {
        await using var rig = HomeRig();
        var agent = AgentRig.WholeHomeAgent("get_states");

        var missing = await Run(rig, "get_states", "{}", agent);
        var empty = await Run(rig, "get_states", "{\"entityIds\":[]}", agent);
        var tooMany = await Run(rig, "get_states", "{\"entityIds\":[" + string.Join(",", Enumerable.Range(0, 21).Select(index => $"\"sensor.x{index}\"")) + "]}", agent);
        var notAList = await Run(rig, "get_states", "{\"entityIds\":\"sensor.outdoor\"}", agent);

        Assert.Contains("1 to 20", missing.GetProperty("error").GetString());
        Assert.Contains("1 to 20", empty.GetProperty("error").GetString());
        Assert.Contains("1 to 20", tooMany.GetProperty("error").GetString());
        Assert.Contains("1 to 20", notAList.GetProperty("error").GetString());
    }

    [Fact]
    public async Task GetStates_SaysSoForAnEntityTheHomeDoesNotKnow()
    {
        await using var rig = HomeRig();

        var answer = await Run(rig, "get_states", "{\"entityIds\":[\"sensor.nothing\"]}", AgentRig.WholeHomeAgent("get_states"));

        Assert.Equal("Home Assistant does not know this entity.", answer.GetProperty("states")[0].GetProperty("error").GetString());
    }

    [Fact]
    public async Task GetHistory_SummarizesANumber()
    {
        await using var rig = HomeRig();
        rig.SetHistory(Outdoor, (rig.Time.Now.AddHours(-3), "1"), (rig.Time.Now.AddHours(-2), "-2"), (rig.Time.Now.AddHours(-1), "-5"));

        var answer = await Run(rig, "get_history", $"{{\"entityId\":\"{Outdoor}\",\"hours\":6}}", AgentRig.WholeHomeAgent("get_history"));

        var history = answer.GetProperty("history");
        Assert.Equal("number", history.GetProperty("kind").GetString());
        Assert.Equal(-5, history.GetProperty("min").GetDouble());
        Assert.Equal(1, history.GetProperty("max").GetDouble());
        Assert.Equal(-5, history.GetProperty("latest").GetDouble());
        Assert.Equal(6, answer.GetProperty("hours").GetInt32());
    }

    [Fact]
    public async Task GetHistory_SummarizesAnOnOffDevice()
    {
        await using var rig = HomeRig();
        rig.SetHistory(Floor, (rig.Time.Now.AddHours(-2), "off"), (rig.Time.Now.AddHours(-1), "on"));

        var answer = await Run(rig, "get_history", $"{{\"entityId\":\"{Floor}\",\"hours\":4}}", AgentRig.WholeHomeAgent("get_history"));

        var history = answer.GetProperty("history");
        Assert.Equal("changes", history.GetProperty("kind").GetString());
        Assert.Equal("on", history.GetProperty("changes")[1].GetProperty("state").GetString());
    }

    [Fact]
    public async Task GetHistory_RefusesAnEntityOutsideTheScope()
    {
        await using var rig = HomeRig();

        var answer = await Run(rig, "get_history", $"{{\"entityId\":\"{Water}\",\"hours\":4}}", Bathroom("get_history"));

        Assert.Equal($"{Water} is not in this agent's scope", answer.GetProperty("error").GetString());
    }

    [Theory]
    [InlineData("{\"entityId\":\"switch.floor_heat\",\"hours\":0}")]
    [InlineData("{\"entityId\":\"switch.floor_heat\",\"hours\":73}")]
    [InlineData("{\"entityId\":\"switch.floor_heat\"}")]
    [InlineData("{\"hours\":4}")]
    public async Task GetHistory_GivesErrorTextForBadArguments(string arguments)
    {
        await using var rig = HomeRig();

        var answer = await Run(rig, "get_history", arguments, AgentRig.WholeHomeAgent("get_history"));

        Assert.True(answer.TryGetProperty("error", out _));
    }


    // A home with a floor heater in the bathroom, a water heater in the utility room and an outdoor sensor.
    static AgentRig HomeRig()
    {
        var rig = new AgentRig();
        rig.SetEntity(Floor, "off", null, ("friendly_name", "Floor heating"));
        rig.SetEntity(Water, "on", null, ("friendly_name", "Water heater"));
        rig.SetEntity(Outdoor, "-3.5", rig.Time.Now.AddHours(-1), ("friendly_name", "Outdoor temperature"), ("unit_of_measurement", "°C"), ("device_class", "temperature"));
        rig.SetArea(Floor, "Bathroom");
        rig.SetArea(Water, "Utility");
        rig.SetArea(Outdoor, "Utility");
        return rig;
    }

    // An agent that may see only the bathroom.
    static Agent Bathroom(string tool)
    {
        var agent = AgentRig.WholeHomeAgent(tool);
        agent.Scope = new AgentScope { Areas = ["Bathroom"] };
        return agent;
    }

    static async Task<JsonElement> Run(AgentRig rig, string tool, string argumentsJson, Agent agent)
    {
        using var arguments = JsonDocument.Parse(argumentsJson);
        var answer = await rig.Tool(tool).RunAsync(arguments.RootElement.Clone(), rig.Context(agent), CancellationToken.None);

        using var document = JsonDocument.Parse(answer);
        return document.RootElement.Clone();
    }
}
