using Grubbling.Rules;

namespace Grubbling.Expectations;

// The runs and raises waiting to show their effect. Kept in memory and read by the executor tick, like the state checks.
// One per instruction: a raise in steps of one degree is judged from its first step, so a new step does not restart it.
public sealed class PendingEffects
{
    readonly object gate = new();
    readonly List<PendingEffect> waiting = [];

    public void Add(PendingEffect effect)
    {
        lock (gate)
        {
            if (waiting.Any(item => item.InstructionId == effect.InstructionId))
            {
                return;
            }

            waiting.Add(effect);
        }
    }

    public List<PendingEffect> All()
    {
        lock (gate)
        {
            return [.. waiting];
        }
    }

    public void Remove(PendingEffect effect)
    {
        lock (gate)
        {
            waiting.Remove(effect);
        }
    }
}

// One effect to wait for. Started says what Grubbling did, such as "switched on", for the log. Baseline is the sensor's
// reading when it began, which a rise counts from.
public sealed record PendingEffect(
    string InstructionId,
    string EntityId,
    string Started,
    AdjustmentEffect Effect,
    decimal? Baseline,
    DateTimeOffset StartUtc,
    DateTimeOffset DueUtc);
