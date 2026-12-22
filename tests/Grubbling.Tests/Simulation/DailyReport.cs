using System.Globalization;

namespace Grubbling.Tests.Simulation;

// One plain line per device per day, for the test output. It says when the device ran, what its hours cost on average,
// and whether each deadline of that day was met. Example:
// Mon 09 Nov  Water heater  ran 02:00–04:00  avg 0.20 SEK/kWh  ready by 06:30 ✓
public static class DailyReport
{
    public static List<string> Lines(HomeSimulation simulation, IReadOnlyList<DeadlineResult> deadlines)
    {
        var lines = new List<string>();
        foreach (var day in simulation.Days)
        {
            foreach (var goal in simulation.Goals)
            {
                lines.Add(DayLine(simulation, goal, day, deadlines));
            }
        }

        return lines;
    }

    static string DayLine(HomeSimulation simulation, DeviceGoal goal, DateOnly day, IReadOnlyList<DeadlineResult> deadlines)
    {
        var runs = RunPeriods.Of(simulation.Home.History(goal.EntityId), simulation.End);
        var dayStart = SimulationClock.Midnight(day);
        var dayEnd = SimulationClock.Midnight(day.AddDays(1));

        var ran = RanText(runs, day);
        var average = AverageText(simulation, runs, dayStart, dayEnd);
        var ready = ReadyText(goal, day, deadlines);

        return $"{SimulationClock.DayText(day)}  {goal.Name}  ran {ran}  avg {average}  {ready}";
    }

    // The runs that began on this day, in local time. A day without a run says so.
    static string RanText(List<RunPeriod> runs, DateOnly day)
    {
        var times = runs
            .Where(run => SimulationClock.DateOf(run.Start) == day)
            .Select(run => $"{SimulationClock.ClockText(run.Start)}–{SimulationClock.ClockText(run.End)}")
            .ToList();

        return times.Count == 0 ? "nothing" : string.Join(", ", times);
    }

    // The average price over the hours the device was on during the day, in SEK/kWh.
    static string AverageText(HomeSimulation simulation, List<RunPeriod> runs, DateTimeOffset dayStart, DateTimeOffset dayEnd)
    {
        var hours = RunPeriods.HoursIn(runs, dayStart, dayEnd);
        if (hours <= 0)
        {
            return "–";
        }

        var slots = simulation.Scenario.Slots(dayStart, dayEnd);
        var paid = EnergyMath.PaidFor(runs, slots, dayStart, dayEnd);
        return $"{(paid / hours).ToString("0.00", CultureInfo.InvariantCulture)} SEK/kWh";
    }

    // Each deadline that falls on this day, with a tick when the device was ready for it.
    static string ReadyText(DeviceGoal goal, DateOnly day, IReadOnlyList<DeadlineResult> deadlines)
    {
        var today = deadlines
            .Where(deadline => deadline.Device.EntityId == goal.EntityId && deadline.LocalDay == day)
            .ToList();

        if (today.Count == 0)
        {
            return "no deadline";
        }

        return string.Join("  ", today.Select(deadline => $"ready by {deadline.ReadyByText} {(deadline.Met ? "✓" : "✗")}"));
    }
}
