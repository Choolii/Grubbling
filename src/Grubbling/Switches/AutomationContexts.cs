using Grubbling.HomeAssistant;

namespace Grubbling.Switches;

// The automations that ran lately, by the context their actions were started with. Home Assistant gives each state change
// the context of the action that made it, so a change can be traced back to the automation that ran it. Kept in RAM for ten
// minutes. A change that comes later than that is not traced back, and its cause is read from the other facts instead.
public sealed class AutomationContexts(TimeProvider timeProvider)
{
    public static readonly TimeSpan KeepFor = TimeSpan.FromMinutes(10);

    readonly object gate = new();
    readonly Dictionary<string, AutomationRun> runs = new();

    // Called as soon as the event is read, not when it is queued. The state change of its actions can be read right after it.
    public void Remember(AutomationFired fired)
    {
        if (string.IsNullOrEmpty(fired.ContextId))
        {
            return;
        }

        lock (gate)
        {
            var nowUtc = timeProvider.GetUtcNow();
            ForgetOld(nowUtc);
            runs[fired.ContextId] = new AutomationRun(fired.EntityId, fired.AutomationId, fired.Name, nowUtc);
        }
    }

    // The automation that started the context, or null when it is not known or was forgotten.
    public AutomationRun? Find(string? contextId)
    {
        if (string.IsNullOrEmpty(contextId))
        {
            return null;
        }

        lock (gate)
        {
            ForgetOld(timeProvider.GetUtcNow());
            return runs.GetValueOrDefault(contextId);
        }
    }

    void ForgetOld(DateTimeOffset nowUtc)
    {
        var old = runs
            .Where(pair => nowUtc - pair.Value.SeenUtc >= KeepFor)
            .Select(pair => pair.Key)
            .ToList();

        foreach (var contextId in old)
        {
            runs.Remove(contextId);
        }
    }
}
