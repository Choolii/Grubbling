using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.DayPlans;

// Keeps only the newest day plan, in dayplan.json. A new plan replaces the one before it. Register it as a singleton:
// the JsonFile inside holds the lock for the file.
public sealed class DayPlanStore(GrubblingSettings settings)
{
    const string FileName = "dayplan.json";

    readonly JsonFile<DayPlanFile> file = new(Path.Combine(settings.DataDirectory, FileName));

    // When this run of the app last made a plan. Not saved: the first plan after a start is never held back (see DayPlanDue).
    public DateTimeOffset? LastMadeThisRunUtc { get; private set; }

    // Null until a plan has been made.
    public async Task<DayPlan?> LoadAsync(CancellationToken ct = default)
    {
        var data = await file.LoadAsync(ct);
        return data.Plan;
    }

    public async Task SaveAsync(DayPlan plan, CancellationToken ct = default)
    {
        await file.ChangeAsync(data => data.Plan = plan, ct);
        LastMadeThisRunUtc = plan.MadeAtUtc;
    }
}
