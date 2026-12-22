using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.Executor;

// The timed service calls waiting to run, kept in plan.json so they survive a restart.
// Register it as a singleton: the JsonFile and the cache inside must be shared, and this queue is the only writer.
public sealed class PlanQueue(GrubblingSettings settings)
{
    const string FileName = "plan.json";

    readonly JsonFile<List<PlannedAction>> file = new(Path.Combine(settings.DataDirectory, FileName));

    // The tick reads this every few seconds. The parsed list is kept after the first load, and every change clears it,
    // so the file is only read again after something was written.
    List<PlannedAction>? cache;

    readonly SemaphoreSlim gate = new(1, 1);

    // Throws when an action names another instruction, so one instruction cannot replace another's plan by mistake.
    public async Task ReplaceForInstructionAsync(string instructionId, IEnumerable<PlannedAction> actions, CancellationToken ct = default)
    {
        var replacements = actions.ToList();
        if (replacements.Any(action => action.InstructionId != instructionId))
        {
            throw new ArgumentException("Every planned action must name the instruction it replaces.", nameof(actions));
        }

        await WriteAsync(items =>
        {
            items.RemoveAll(item => item.InstructionId == instructionId);
            items.AddRange(replacements);
        }, ct);
    }

    // Soonest first, so the list reads as a timeline.
    public async Task<List<PlannedAction>> ListAsync(CancellationToken ct = default)
    {
        var items = await LoadCachedAsync(ct);
        return items.OrderBy(item => item.AtUtc).ToList();
    }

    // Returns how many were removed. Called when an instruction is paused or deleted, so its plan does not run.
    public async Task<int> RemoveForInstructionAsync(string instructionId, CancellationToken ct = default)
    {
        var removed = 0;

        await WriteAsync(items =>
        {
            removed = items.RemoveAll(item => item.InstructionId == instructionId);
        }, ct);

        return removed;
    }

    // Removes the due actions from the file and returns them, before anything runs them. If the app crashes while
    // they run, the actions are lost rather than repeated. Losing one heater command is safer than switching it on twice.
    // Nothing is written when nothing is due. The tick runs every 15 seconds, and each write wears the SD card of a
    // Raspberry Pi, so an empty tick must not touch the disk.
    public async Task<List<PlannedAction>> TakeDueAsync(DateTimeOffset nowUtc, CancellationToken ct = default)
    {
        var items = await LoadCachedAsync(ct);
        if (!items.Any(item => item.AtUtc <= nowUtc))
        {
            return [];
        }

        // Checked again inside the write, because another request may have changed the file since the read above.
        var due = new List<PlannedAction>();
        await WriteAsync(list =>
        {
            due = list.Where(item => item.AtUtc <= nowUtc).OrderBy(item => item.AtUtc).ToList();
            list.RemoveAll(item => item.AtUtc <= nowUtc);
        }, ct);

        return due;
    }

    async Task<List<PlannedAction>> LoadCachedAsync(CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            cache ??= await file.LoadAsync(ct);
            return cache;
        }
        finally
        {
            gate.Release();
        }
    }

    // The cache is cleared even when the write fails. The next read then goes to the file, which is the truth.
    async Task WriteAsync(Action<List<PlannedAction>> change, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            await file.ChangeAsync(change, ct);
        }
        finally
        {
            cache = null;
            gate.Release();
        }
    }
}
