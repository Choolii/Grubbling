namespace Grubbling.Automations;

// One lock for every change to a rule's automation in Home Assistant, together with the instruction that goes with it.
// Activate, pause, delete, restore, let-go, the loop guard and the sync pass all take it, so none of them can interleave:
// a sync pass cannot delete an automation between its write and the save that makes the rule active, and a pause cannot
// be undone by a sync pass that read the instruction before the pause. The lock is not reentrant, so a method that takes
// it must not call another one that does; AutomationSync's methods assume the caller holds it.
public sealed class AutomationGate
{
    readonly SemaphoreSlim gate = new(1, 1);

    public async Task<T> RunAsync<T>(Func<Task<T>> work, CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        try
        {
            return await work();
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task RunAsync(Func<Task> work, CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        try
        {
            await work();
        }
        finally
        {
            gate.Release();
        }
    }
}
