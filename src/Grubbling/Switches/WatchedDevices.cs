using Grubbling.Rules;

namespace Grubbling.Switches;

// The devices whose switches are kept (see SwitchWatch). Every state change in the home asks for this, so it is worked out
// again only when an instruction was saved or deleted, not on every change. A singleton, as the set is kept inside.
public sealed class WatchedDevices(InstructionStore instructions)
{
    readonly object gate = new();
    HashSet<string> devices = new();
    int seenChanges = -1;

    public async Task<bool> ContainsAsync(string entityId, CancellationToken ct)
    {
        // The count is read before the list. A save in between only makes the next call work it out once more.
        var changes = instructions.Changes;
        if (changes != seenChanges)
        {
            var found = SwitchWatch.DevicesOf(await instructions.ListAsync(ct));
            Remember(found, changes);
        }

        lock (gate)
        {
            return devices.Contains(entityId);
        }
    }

    void Remember(HashSet<string> found, int changes)
    {
        lock (gate)
        {
            devices = found;
            seenChanges = changes;
        }
    }
}
