namespace Grubbling.Inventory;

// Only one inventory job goes at a time: a run, or an answer to its questions. The gate says whether one is going.
// Register it as a singleton, so every request sees the same gate.
public sealed class InventoryGate
{
    readonly object locker = new();

    bool busy;

    public bool IsBusy
    {
        get
        {
            lock (locker)
            {
                return busy;
            }
        }
    }

    // True when the caller now holds the gate. The caller must call End when its job is finished.
    public bool TryBegin()
    {
        lock (locker)
        {
            if (busy)
            {
                return false;
            }

            busy = true;
            return true;
        }
    }

    public void End()
    {
        lock (locker)
        {
            busy = false;
        }
    }
}
