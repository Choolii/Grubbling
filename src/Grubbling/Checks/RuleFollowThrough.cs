using Grubbling.HomeAssistant;
using Grubbling.Rules;

namespace Grubbling.Checks;

// What a rule run should have done to its devices, and whether they did it. Pure: the caller passes in the states.
public static class RuleFollowThrough
{
    // The state a device should be in after its service ran. Only plain on/off devices and covers are judged. A climate or
    // water heater turns on into a mode such as "heat", not "on", so those are not judged rather than judged wrongly.
    static readonly Dictionary<string, string> ExpectedStates = new()
    {
        ["switch.turn_on"] = "on",
        ["switch.turn_off"] = "off",
        ["light.turn_on"] = "on",
        ["light.turn_off"] = "off",
        ["fan.turn_on"] = "on",
        ["fan.turn_off"] = "off",
        ["input_boolean.turn_on"] = "on",
        ["input_boolean.turn_off"] = "off",
        ["cover.open_cover"] = "open",
        ["cover.close_cover"] = "closed"
    };

    // The calls of a rule as they are written down when it runs. Nothing is read from the devices yet.
    public static List<RuleRunAction> ExpectedActions(IEnumerable<RuleAction> actions)
    {
        return actions
            .Select(action => new RuleRunAction
            {
                Service = action.Service ?? string.Empty,
                EntityId = action.EntityId,
                Expected = ExpectedStateOf(action.Service, action.EntityId)
            })
            .ToList();
    }

    // Null when the call is not judged, such as a notification or a call with no device.
    public static string? ExpectedStateOf(string? service, string? entityId)
    {
        if (service is null || string.IsNullOrWhiteSpace(entityId))
        {
            return null;
        }

        return ExpectedStates.GetValueOrDefault(service);
    }

    // Reads each judged device once. A device with no known state keeps Followed null. A device that is unavailable did not
    // follow, so it counts as a miss, and the state it reports is shown.
    public static List<RuleRunAction> Judge(IEnumerable<RuleRunAction> actions, Func<string, EntityState?> lookup)
    {
        return actions.Select(action => JudgeOne(action, lookup)).ToList();
    }

    static RuleRunAction JudgeOne(RuleRunAction action, Func<string, EntityState?> lookup)
    {
        if (action.Expected is null || action.EntityId is null)
        {
            return action;
        }

        var state = lookup(action.EntityId);
        if (state is null)
        {
            return action;
        }

        return action with
        {
            Actual = state.State,
            Followed = string.Equals(state.State, action.Expected, StringComparison.OrdinalIgnoreCase)
        };
    }
}
