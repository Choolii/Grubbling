using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.DayPlans;

// The checks of the lowerings, kept in adjustment-checks.json. Only the last 30 days are kept, so the file stays small.
// Register it as a singleton: the JsonFile inside holds the lock for the file.
public sealed class AdjustmentCheckStore(GrubblingSettings settings)
{
    public static readonly TimeSpan KeepFor = TimeSpan.FromDays(30);

    const string FileName = "adjustment-checks.json";

    readonly JsonFile<List<AdjustmentCheck>> file = new(Path.Combine(settings.DataDirectory, FileName));

    // The older checks are dropped on every save. "Older" is measured from the new check, so the file never holds a
    // check that is more than 30 days older than the newest one.
    public Task AddAsync(AdjustmentCheck check, CancellationToken ct = default)
    {
        return file.ChangeAsync(checks =>
        {
            checks.Add(check);
            checks.RemoveAll(item => item.EndedUtc < check.EndedUtc - KeepFor);
        }, ct);
    }

    public Task<List<AdjustmentCheck>> LoadAllAsync(CancellationToken ct = default)
    {
        return file.LoadAsync(ct);
    }
}
