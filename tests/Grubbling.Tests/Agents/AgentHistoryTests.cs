using System.Globalization;
using System.Text.Json;
using Grubbling.Agents;
using Grubbling.HomeAssistant;
using Xunit;

namespace Grubbling.Tests.Agents;

// The history summary the get_history tool gives. Read from its JSON, so the test sees what the AI sees.
public sealed class AgentHistoryTests
{
    static readonly DateTimeOffset Start = new(2026, 11, 6, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ANumberGivesItsRangeAndLatestValue()
    {
        var states = Readings(("10", 0), ("-3.5", 1), ("4", 2));

        var summary = Read(states);

        Assert.Equal("number", summary.GetProperty("kind").GetString());
        Assert.Equal(-3.5, summary.GetProperty("min").GetDouble());
        Assert.Equal(10, summary.GetProperty("max").GetDouble());
        Assert.Equal(4, summary.GetProperty("latest").GetDouble());
    }

    [Fact]
    public void ANumberShowsEveryReadingWhenThereAreFew()
    {
        var states = Readings(("1", 0), ("2", 1), ("3", 2));

        var readings = Read(states).GetProperty("readings").EnumerateArray().ToList();

        Assert.Equal(3, readings.Count);
        Assert.Equal("2026-11-06 01:00", readings[1].GetProperty("time").GetString());
        Assert.Equal(2, readings[1].GetProperty("value").GetDouble());
    }

    [Fact]
    public void ANumberWithManyReadingsShowsTwentyFourEvenlySpread()
    {
        var states = Enumerable.Range(0, 100)
            .Select(index => State(index.ToString(), index))
            .ToList();

        var readings = Read(states).GetProperty("readings").EnumerateArray().ToList();

        Assert.Equal(24, readings.Count);
        Assert.Equal(0, readings[0].GetProperty("value").GetDouble());
        Assert.Equal(99, readings[^1].GetProperty("value").GetDouble());
    }

    [Fact]
    public void AnOnOffDeviceGivesItsChangesWithLocalTimes()
    {
        var states = new List<EntityState>
        {
            State("off", 0),
            State("on", 1),
            State("off", 2)
        };

        var summary = Read(states);

        Assert.Equal("changes", summary.GetProperty("kind").GetString());
        Assert.Equal(3, summary.GetProperty("count").GetInt32());
        var changes = summary.GetProperty("changes").EnumerateArray().ToList();
        Assert.Equal("on", changes[1].GetProperty("state").GetString());
        Assert.Equal("2026-11-06 01:00", changes[1].GetProperty("time").GetString());
    }

    [Fact]
    public void AStateThatRepeatsIsNotAChange()
    {
        var states = new List<EntityState>
        {
            State("on", 0),
            State("on", 1),
            State("off", 2)
        };

        var summary = Read(states);

        Assert.Equal(2, summary.GetProperty("count").GetInt32());
    }

    [Fact]
    public void AtMost50ChangesAreShown_TheNewestOnes()
    {
        var states = Enumerable.Range(0, 80)
            .Select(index => State(index % 2 == 0 ? "on" : "off", index))
            .ToList();

        var summary = Read(states);

        Assert.Equal(80, summary.GetProperty("count").GetInt32());
        var changes = summary.GetProperty("changes").EnumerateArray().ToList();
        Assert.Equal(50, changes.Count);
        Assert.Equal(Start.AddHours(79).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), changes[^1].GetProperty("time").GetString());
    }

    [Fact]
    public void NoHistoryIsSaidPlainly()
    {
        var summary = Read([]);

        Assert.Equal("none", summary.GetProperty("kind").GetString());
        Assert.Contains("No history", summary.GetProperty("note").GetString());
    }

    // A reading named by its hour since the start of the day, in UTC. The home's zone is UTC here, so the hour is the same.
    static EntityState State(string state, int hour)
    {
        var time = Start.AddHours(hour);
        return new EntityState { EntityId = "sensor.test", State = state, LastChanged = time, LastUpdated = time };
    }

    static List<EntityState> Readings(params (string State, int Hour)[] items)
    {
        return items.Select(item => State(item.State, item.Hour)).ToList();
    }

    static JsonElement Read(List<EntityState> states)
    {
        var json = JsonSerializer.Serialize(AgentHistory.Summarize(states, TimeZoneInfo.Utc));
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
