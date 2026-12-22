using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.Inventory;

// Keeps only the newest inventory run, in inventory.json. A new run replaces the one before it. Register it as a singleton:
// the JsonFile inside holds the lock for the file.
public sealed class InventoryStore(GrubblingSettings settings)
{
    const string FileName = "inventory.json";

    public const string StoppedText = "The run stopped before it finished. Run it again.";

    readonly JsonFile<InventoryFile> file = new(Path.Combine(settings.DataDirectory, FileName));

    public async Task<InventoryRun?> LoadAsync(CancellationToken ct = default)
    {
        var data = await file.LoadAsync(ct);
        return data.Run;
    }

    public Task SaveAsync(InventoryRun run, CancellationToken ct = default)
    {
        return file.ChangeAsync(data => data.Run = run, ct);
    }

    // Called once when the app starts. No run can be going then, so one still marked running was cut off by a stop or a crash.
    public async Task FailStaleRunAsync(CancellationToken ct = default)
    {
        await ChangeAsync(run =>
        {
            if (run.Status != InventoryStatus.Running)
            {
                return;
            }

            run.Status = InventoryStatus.Failed;
            run.Problem = StoppedText;
            run.Progress = null;
        }, ct);
    }

    // Reads and changes the saved run under one lock, so two changes cannot undo each other. False when there is no run.
    public async Task<bool> ChangeAsync(Action<InventoryRun> change, CancellationToken ct = default)
    {
        var changed = false;

        await file.ChangeAsync(data =>
        {
            if (data.Run is null)
            {
                return;
            }

            change(data.Run);
            changed = true;
        }, ct);

        return changed;
    }
}


// The whole content of inventory.json. JsonFile needs a class with a parameterless constructor, so the run sits in one.
public sealed class InventoryFile
{
    public InventoryRun? Run { get; set; }
}

