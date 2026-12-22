using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.Automations;

// The ids of the automations Grubbling has written and not removed yet, kept in automations.json. Home Assistant has no list
// of automations by id that the add-on can read, so this is how Grubbling finds its own again, for example one whose
// instruction is gone. Register it as a singleton: the JsonFile inside holds the lock for the file.
public sealed class AutomationLedger(GrubblingSettings settings)
{
    const string FileName = "automations.json";

    readonly JsonFile<List<string>> file = new(Path.Combine(settings.DataDirectory, FileName));

    public Task<List<string>> ListAsync(CancellationToken ct = default)
    {
        return file.LoadAsync(ct);
    }

    public Task AddAsync(string automationId, CancellationToken ct = default)
    {
        return file.ChangeAsync(ids =>
        {
            if (!ids.Contains(automationId))
            {
                ids.Add(automationId);
            }
        }, ct);
    }

    public Task RemoveAsync(string automationId, CancellationToken ct = default)
    {
        return file.ChangeAsync(ids => ids.Remove(automationId), ct);
    }
}
