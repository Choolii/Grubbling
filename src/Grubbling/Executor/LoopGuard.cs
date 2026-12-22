using Grubbling.Rules;

namespace Grubbling.Executor;

// Stops a rule that keeps firing, such as one that turns a switch on and then off again in a loop.
// The count is kept in RAM. After a restart the count starts over, which is acceptable: a loop that
// survives a restart would trip again within minutes.
public sealed class LoopGuard(InstructionStore instructions, ActionLog log, PlanQueue plan)
{
    // Ten fires in ten minutes is far more than a schedule or a state change needs. Beyond that, a rule is almost
    // always feeding itself.
    public const int MaxFires = 10;

    // Long enough to catch a slow loop, short enough that normal use never reaches the limit.
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

    readonly object gate = new();
    readonly Dictionary<string, List<DateTimeOffset>> firesByInstruction = new();

    // Returns true when this fire is over the limit. The history is kept, so the rule stays stopped if the pause fails
    // and the next fire trips the guard again. It is only cleared after a pause that succeeded.
    public bool RecordFire(string instructionId, DateTimeOffset nowUtc)
    {
        lock (gate)
        {
            var fires = PruneAndAdd(instructionId, nowUtc);
            return fires.Count > MaxFires;
        }
    }

    // How many fires fall in the window now. Used for the reason in the log, so the number is the real count.
    public int CountInWindow(string instructionId, DateTimeOffset nowUtc)
    {
        lock (gate)
        {
            var fires = firesByInstruction.GetValueOrDefault(instructionId) ?? [];
            fires.RemoveAll(time => nowUtc - time >= Window);
            return fires.Count;
        }
    }

    // Called after RecordFire returned true. Pauses the instruction, takes its planned actions off the plan, and logs
    // the reason. No LLM is involved, so a loop can be stopped even when the AI is not reachable.
    public async Task PauseAsync(string instructionId, DateTimeOffset nowUtc, CancellationToken ct = default)
    {
        var instruction = await instructions.GetAsync(instructionId, ct);

        // Already not active, such as paused by the user a moment ago. Nothing is running, so the history is not needed.
        if (instruction is null || instruction.Status != InstructionStatus.Active)
        {
            ClearHistory(instructionId);
            return;
        }

        var count = CountInWindow(instructionId, nowUtc);
        instruction.Status = InstructionStatus.Paused;
        await instructions.SaveAsync(instruction, ct);
        await plan.RemoveForInstructionAsync(instructionId, ct);
        ClearHistory(instructionId);

        var message = $"Fired {count} times in {(int)Window.TotalMinutes} minutes, so Grubbling paused it to stop a loop.";
        var entry = new LogEntry
        {
            TimeUtc = nowUtc,
            Kind = LogKinds.Paused,
            InstructionId = instructionId,
            Message = message
        };

        await log.AddAsync(entry, ct);
    }

    List<DateTimeOffset> PruneAndAdd(string instructionId, DateTimeOffset nowUtc)
    {
        var fires = firesByInstruction.GetValueOrDefault(instructionId) ?? [];
        fires.RemoveAll(time => nowUtc - time >= Window);
        fires.Add(nowUtc);
        firesByInstruction[instructionId] = fires;
        return fires;
    }

    void ClearHistory(string instructionId)
    {
        lock (gate)
        {
            firesByInstruction.Remove(instructionId);
        }
    }
}
