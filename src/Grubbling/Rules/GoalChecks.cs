using Grubbling.HomeModel;

namespace Grubbling.Rules;

// Checks a goal: the device, how long it must run, and the times it must be ready by.
public static class GoalChecks
{
    const decimal MinRunHours = 0.25m;
    const decimal MaxRunHours = 12m;

    // Only devices that can run at a time of the planner's choosing. A cover or a lock cannot be planned that way.
    public static readonly HashSet<string> PlannableDomains =
        ["switch", "input_boolean", "fan", "light", "climate", "water_heater"];

    public static void Check(Goal goal, Dictionary<string, HomeDevice> devices, Findings findings)
    {
        var device = EntityChecks.FindDevice(goal.EntityId, "The goal", devices, findings);
        if (device is not null)
        {
            CheckDevice(device, findings);
        }

        CheckRunHours(goal.RunHours, findings);
        CheckReadyBy(goal.ReadyBy, findings);
        ScheduleChecks.CheckDays(goal.Days, findings);
    }

    static void CheckDevice(HomeDevice device, Findings findings)
    {
        EntityChecks.CheckNotProtected(device, "plan it", findings);

        if (!PlannableDomains.Contains(device.Domain))
        {
            findings.AddProblem($"{device.EntityId} cannot be planned. A goal needs a switch, input_boolean, fan, light, climate or water_heater.");
        }
    }

    // The shiftable and power warnings. They are warnings and not problems, because the goal still works without them
    // and the planner just does a worse job. They depend only on the profile the user set, so they are worked out
    // each time the instruction is read and never stored. Saving the device then changes them at once.
    public static List<string> DeviceWarnings(Goal goal, DeviceProfile? profile)
    {
        var warnings = new List<string>();
        var entityId = goal.EntityId;
        if (string.IsNullOrWhiteSpace(entityId))
        {
            return warnings;
        }

        if (profile?.CanShift != true)
        {
            warnings.Add($"{entityId} is not marked as shiftable. Mark it as shiftable so the planner can move its run.");
        }

        if (profile?.PowerKw is null)
        {
            warnings.Add($"{entityId} has no power draw set, so its cost cannot be estimated.");
        }

        return warnings;
    }

    static void CheckRunHours(decimal runHours, Findings findings)
    {
        if (runHours < MinRunHours || runHours > MaxRunHours)
        {
            findings.AddProblem("The goal needs runHours between 0.25 and 12.");
        }
    }

    static void CheckReadyBy(List<string>? readyBy, Findings findings)
    {
        if (readyBy is not { Count: > 0 })
        {
            findings.AddProblem("The goal needs at least one readyBy time, such as 06:30.");
            return;
        }

        foreach (var time in readyBy)
        {
            if (!ScheduleChecks.IsClockTime(time))
            {
                findings.AddProblem("Each readyBy time must be HH:mm, such as 06:30.");
            }
        }
    }
}
