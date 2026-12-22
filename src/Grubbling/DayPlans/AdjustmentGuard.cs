namespace Grubbling.DayPlans;

// One guard sensor as it reads now. Value is null when the sensor has no number: it is missing, unavailable or unknown.
// ChangedUtc is when its state last changed, which for a sensor without a number is when it lost it.
public sealed record GuardReading(string Name, decimal? Value, DateTimeOffset ChangedUtc = default);

// The guards that stop a change. A guard sensor below the lower limit stops a lowering, and one above the upper limit stops
// a raise. A sensor with no number stops either, because unknown counts as unsafe. Pure.
public static class AdjustmentGuard
{
    // A house does not get cold or hot in this time, and most dropouts are over by then.
    public static readonly TimeSpan DropoutGrace = TimeSpan.FromMinutes(15);

    public static bool JustDroppedOut(GuardReading reading, DateTimeOffset nowUtc)
    {
        return reading.Value is null && nowUtc - reading.ChangedUtc < DropoutGrace;
    }

    // The sentence that says why a lowering is stopped, or null when every guard sensor is fine.
    public static string? Problem(IReadOnlyList<GuardReading> readings, decimal below)
    {
        foreach (var reading in readings)
        {
            if (reading.Value is not { } value)
            {
                return $"{reading.Name} has no reading.";
            }

            if (value < below)
            {
                return $"{reading.Name} is {DayPlanText.Degrees(value)}, under {DayPlanText.Degrees(below)}.";
            }
        }

        return null;
    }

    // The sentence that says why a raise is stopped, or null when every guard sensor is fine.
    public static string? RaiseProblem(IReadOnlyList<GuardReading> readings, decimal above)
    {
        foreach (var reading in readings)
        {
            if (reading.Value is not { } value)
            {
                return $"{reading.Name} has no reading.";
            }

            if (value > above)
            {
                return $"{reading.Name} is {DayPlanText.Degrees(value)}, over {DayPlanText.Degrees(above)}.";
            }
        }

        return null;
    }
}
