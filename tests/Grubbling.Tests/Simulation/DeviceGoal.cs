using Grubbling.Rules;

namespace Grubbling.Tests.Simulation;

// One device with a goal, as the user would set it: its name in the report, its entity, and the goal itself. OneRun is
// set for an appliance whose program must run in one go.
public sealed record DeviceGoal(string Name, string EntityId, decimal RunHours, string[] ReadyBy, string[]? Days = null, bool OneRun = false)
{
    public Goal ToGoal()
    {
        return new Goal
        {
            EntityId = EntityId,
            RunHours = RunHours,
            ReadyBy = ReadyBy.ToList(),
            Days = Days?.ToList(),
            OneRun = OneRun
        };
    }

    // Whether the goal wants this day. "mon" to "sun", in any case, as the user writes them.
    public bool CoversDay(DateOnly day)
    {
        if (Days is null)
        {
            return true;
        }

        var name = day.DayOfWeek.ToString()[..3];
        return Days.Contains(name, StringComparer.OrdinalIgnoreCase);
    }
}
