using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Rules;

namespace Grubbling.DayPlans;

// The temperature of a place whose heater runs in turns: the average of its guard sensors, so one sensor by the heater
// or one in a cold corner does not decide alone. A climate device counts with its own reading. A sensor with no number,
// or one that has not reported for a long time, such as one with a flat battery, is left out. Pure.
public static class RunTemperature
{
    // Long enough for a sensor that only reports when the temperature changes, on a still night.
    public static readonly TimeSpan StaleAfter = TimeSpan.FromHours(6);

    public static Reading? Read(IEnumerable<EntityState?> states, DateTimeOffset nowUtc)
    {
        var used = new List<(EntityState State, decimal Value)>();
        foreach (var state in states)
        {
            if (state is null || IsStale(state, nowUtc) || DeviceReadings.NumberOf(state) is not { } value)
            {
                continue;
            }

            used.Add((state, value));
        }

        if (used.Count == 0)
        {
            return null;
        }

        var average = Math.Round(used.Average(item => item.Value), 1);
        var words = used.Count == 1
            ? $"{HomeOverview.ResolveName(used[0].State)} is {DayPlanText.Degrees(average)}"
            : $"The average of {used.Count} sensors is {DayPlanText.Degrees(average)}";

        return new Reading(average, words);
    }

    // A state with no time at all says nothing about its age, so it is not counted as stale.
    static bool IsStale(EntityState state, DateTimeOffset nowUtc)
    {
        return state.LastSeen != default && nowUtc - state.LastSeen > StaleAfter;
    }

    // The sentence that says the place is under the floor, or null when it is not.
    public static string? FloorProblem(Reading? reading, decimal? floor)
    {
        if (reading is null || floor is null || reading.Value >= floor)
        {
            return null;
        }

        return $"{reading.Words}, under {DayPlanText.Degrees(floor.Value)}.";
    }

    // The sentence that says the place is over the ceiling, or null when it is not.
    public static string? CeilingProblem(Reading? reading, decimal? ceiling)
    {
        if (reading is null || ceiling is null || reading.Value <= ceiling)
        {
            return null;
        }

        return $"{reading.Words}, over {DayPlanText.Degrees(ceiling.Value)}.";
    }

    // Words names the sensor, or says how many were averaged, for the log.
    public sealed record Reading(decimal Value, string Words);
}
