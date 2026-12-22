using Grubbling.HomeAssistant;

namespace Grubbling.Agents;

// Turns an entity's history into a short summary, rather than every raw point. Pure, so the tests read the same answer
// the AI gets. A number gives its range and a spread of readings. Anything else gives its changes.
public static class AgentHistory
{
    // The readings a number shows, spread evenly over the period.
    public const int SampleCount = 24;

    // The changes a switch or a text state shows. The newest are kept, since the end of a period is what matters most.
    public const int ChangeLimit = 50;

    public static object Summarize(List<EntityState> states, TimeZoneInfo zone)
    {
        if (states.Count == 0)
        {
            return new { kind = "none", note = "No history was recorded for this period." };
        }

        // The newest state decides the shape. A sensor with a gap of "unavailable" in between is still a number.
        if (StateValues.NumberOf(states[^1].State) is not null)
        {
            return Numbers(states, zone);
        }

        return Changes(states, zone);
    }

    static object Numbers(List<EntityState> states, TimeZoneInfo zone)
    {
        var readings = states
            .Select(state => (Time: state.LastChanged, Value: StateValues.NumberOf(state.State)))
            .Where(reading => reading.Value is not null)
            .Select(reading => (reading.Time, Value: reading.Value!.Value))
            .ToList();

        return new
        {
            kind = "number",
            min = readings.Min(reading => reading.Value),
            max = readings.Max(reading => reading.Value),
            latest = readings[^1].Value,
            readings = Spread(readings).Select(reading => new
            {
                time = AgentFormat.Local(reading.Time, zone),
                value = reading.Value
            }).ToList()
        };
    }

    // Every reading when there are few, otherwise SampleCount readings from the first to the last, evenly apart.
    static List<(DateTimeOffset Time, decimal Value)> Spread(List<(DateTimeOffset Time, decimal Value)> readings)
    {
        if (readings.Count <= SampleCount)
        {
            return readings;
        }

        var sample = new List<(DateTimeOffset Time, decimal Value)>();
        for (var index = 0; index < SampleCount; index++)
        {
            var position = (int)((long)index * (readings.Count - 1) / (SampleCount - 1));
            sample.Add(readings[position]);
        }

        return sample;
    }

    // A state that repeats the one before it is not a change, so it is not listed.
    static object Changes(List<EntityState> states, TimeZoneInfo zone)
    {
        var changes = new List<(DateTimeOffset Time, string State)>();
        string? previous = null;
        foreach (var state in states)
        {
            if (state.State != previous)
            {
                changes.Add((state.LastChanged, state.State));
            }

            previous = state.State;
        }

        return new
        {
            kind = "changes",
            count = changes.Count,
            changes = changes
                .TakeLast(ChangeLimit)
                .Select(change => new { time = AgentFormat.Local(change.Time, zone), state = change.State })
                .ToList()
        };
    }
}
