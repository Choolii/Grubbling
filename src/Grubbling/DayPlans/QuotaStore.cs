using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.DayPlans;

// Keeps the quotas' counts, in quotas.json. Register it as a singleton: the JsonFile inside holds the lock for the file.
public sealed class QuotaStore(GrubblingSettings settings)
{
    readonly JsonFile<List<QuotaRecord>> file = new(Path.Combine(settings.DataDirectory, "quotas.json"));

    public Task<List<QuotaRecord>> ListAsync(CancellationToken ct = default)
    {
        return file.LoadAsync(ct);
    }

    // A record replaces the one before it for the same instruction.
    public Task PutAsync(QuotaRecord record, CancellationToken ct = default)
    {
        return file.ChangeAsync(records =>
        {
            records.RemoveAll(item => item.InstructionId == record.InstructionId);
            records.Add(record);
        }, ct);
    }

    public Task DropAsync(string instructionId, CancellationToken ct = default)
    {
        return file.ChangeAsync(records => records.RemoveAll(item => item.InstructionId == instructionId), ct);
    }
}
