using Grubbling.Planner;

namespace Grubbling.Tests.Simulation;

// One deadline of one device: the window in which it had to run, and how long it really ran in that window.
public sealed record DeadlineResult(DeviceGoal Device, GoalWindow Window, decimal OnHours)
{
    public bool Met => OnHours >= Device.RunHours;

    public DateOnly LocalDay => SimulationClock.DateOf(Window.DeadlineUtc);

    public string ReadyByText => SimulationClock.ClockText(Window.DeadlineUtc);

    // "Water heater ready by 06:30 on Mon 09 Nov", the way a failure names the deadline.
    public string Label => $"{Device.Name} ready by {ReadyByText} on {SimulationClock.DayText(LocalDay)}";
}
