using Grubbling.HomeAssistant;
using Grubbling.HomeModel;

namespace Grubbling.DayPlans;

// Reads the watch list of the newest plan against the states now. An item that became true after the plan was made
// fires, and the planner then makes a new plan that says what happened. The states come from the cache where it has them.
public sealed class DayPlanWatchFiring(DeviceLookup devices)
{
    // The first item that fired, or null when none did.
    public async Task<WatchEvent?> FirstAsync(DayPlan plan, CancellationToken ct)
    {
        foreach (var item in plan.Watch)
        {
            if (item.TrueWhenMade)
            {
                continue;
            }

            var state = await devices.FindStateAsync(item.EntityId, ct);
            if (state is null || StateValues.NumberOf(state.State) is not { } value)
            {
                continue;
            }

            if (DayPlanWatchChecks.Crosses(item, value))
            {
                return new WatchEvent(item.Reason, EventText(HomeOverview.ResolveName(state), value, item));
            }
        }

        return null;
    }

    // "Sovrum Master Temperature is 19.4 °C, under 20.5." Only the limit that was crossed is named.
    static string EventText(string name, decimal value, DayPlanWatch item)
    {
        var reading = $"{name} is {DayPlanText.Degrees(value)}";
        if (item.Below is { } below && value < below)
        {
            return $"{reading}, under {DayPlanText.Number(below)}.";
        }

        return $"{reading}, over {DayPlanText.Number(item.Above!.Value)}.";
    }
}

// What fired. Reason becomes the plan's trigger, and Text is what the AI is told as the event.
public sealed record WatchEvent(string Reason, string Text);
